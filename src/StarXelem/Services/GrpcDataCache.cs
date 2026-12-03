using System.Globalization;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Sc.External.Services.Entitygraph.V1;

using StarXelem.Models;

namespace StarXelem.Services;

/// <summary>
/// Cache des réponses gRPC dans un fichier SQLite dédié (<c>cache.db</c>). Il est distinct de <c>database.db</c>,
/// qui est supprimée et reconstruite à chaque nouvelle version du jeu.
/// </summary>
/// <remarks>
/// Le cache se répare seul, sans intervention de l'utilisateur :
/// <list type="bullet">
/// <item>chaque entrée porte l'empreinte du format qui l'a écrite (<see cref="SchemaVersion"/> et définitions gRPC de
/// <c>StarBreaker.Grpc.dll</c>) ; une entrée d'une autre empreinte est supprimée au démarrage, sans être relue ;</item>
/// <item>une entrée que l'écran ne parvient pas à relire est supprimée par <see cref="InvalidateAsync"/> ;</item>
/// <item>une structure de tables d'une autre version (<see cref="LayoutVersion"/>) est recréée vide ;</item>
/// <item>un fichier endommagé, qui n'est plus une base SQLite lisible, est supprimé puis recréé.</item>
/// </list>
/// Dans tous les cas l'écran retombe sur un chargement auprès du jeu, comme sans cache.
/// </remarks>
public sealed class GrpcDataCache : IGrpcDataCache
{
    /// <summary>
    /// Version du format des données sérialisées par <see cref="GrpcCachePayload"/> : à incrémenter dès que ce format change,
    /// les entrées de l'ancienne version sont alors supprimées.
    /// </summary>
    public const int SchemaVersion = 1;

    /// <summary>Version de la structure des tables (<c>PRAGMA user_version</c>) : une autre version entraîne leur recréation.</summary>
    public const int LayoutVersion = 2;

    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    private readonly IP4kService _p4kService;
    private readonly IGrpcClientService _grpcClientService;
    private readonly ILogger<GrpcDataCache> _logger;
    private readonly string _databasePath;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _isInitialized;

    /// <summary>
    /// Initialise le cache dans le dossier de données local de l'application.
    /// </summary>
    public GrpcDataCache(IP4kService p4kService, IGrpcClientService grpcClientService, ILogger<GrpcDataCache> logger)
        : this(p4kService, grpcClientService, logger,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarXelem", "cache.db"))
    {
    }

    /// <summary>
    /// Initialise le cache dans le fichier indiqué.
    /// </summary>
    public GrpcDataCache(IP4kService p4kService, IGrpcClientService grpcClientService, ILogger<GrpcDataCache> logger, string databasePath)
    {
        _p4kService = p4kService;
        _grpcClientService = grpcClientService;
        _logger = logger;
        _databasePath = databasePath;

        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString();
    }

    /// <summary>
    /// Empreinte du format des entrées : version du format de l'application et identifiant du module qui porte les définitions gRPC.
    /// Une mise à jour de <c>StarBreaker.Grpc.dll</c> (nouvelle version des échanges avec le jeu) change l'empreinte. Le type de référence doit
    /// venir de cette DLL : un type de l'application (<c>EntityItemQueryResult</c>) changeait l'empreinte, et vidait le cache, à chaque compilation.
    /// </summary>
    public static string Fingerprint { get; } = string.Create(CultureInfo.InvariantCulture,
        $"{SchemaVersion}:{typeof(EntityNodeProperties).Assembly.ManifestModule.ModuleVersionId:N}");

    /// <inheritdoc />
    public async Task<CachedDataset<byte[]>?> LoadAsync(string datasetKey, CancellationToken token = default)
    {
        var channel = _p4kService.SelectedP4KFile?.ChannelName;
        if (string.IsNullOrEmpty(channel))
        {
            return null;
        }

        string? accountKey = null;
        try
        {
            await using var connection = await OpenAsync(token).ConfigureAwait(false);
            accountKey = GetConnectedAccountKey() ?? await GetLastAccountKeyAsync(connection, channel, token).ConfigureAwait(false);
            if (accountKey == null)
            {
                return null;
            }

            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT FetchedAtUtc, Format, Payload FROM GrpcDataset
                WHERE Channel = $channel AND AccountKey = $account AND DatasetKey = $dataset
                """;
            command.Parameters.AddWithValue("$channel", channel);
            command.Parameters.AddWithValue("$account", accountKey);
            command.Parameters.AddWithValue("$dataset", datasetKey);

            string fetchedAtText;
            string format;
            byte[] payload;
            await using (var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false))
            {
                if (!await reader.ReadAsync(token).ConfigureAwait(false))
                {
                    return null;
                }

                fetchedAtText = reader.GetString(0);
                format = reader.GetString(1);
                payload = (byte[])reader.GetValue(2);
            }

            if (format != Fingerprint
                || !DateTimeOffset.TryParse(fetchedAtText, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var fetchedAt))
            {
                _logger.LogInformation("Cache {Dataset} d'un autre format, supprimé", datasetKey);
                await DeleteAsync(connection, channel, accountKey, datasetKey, token).ConfigureAwait(false);
                return null;
            }

            return new CachedDataset<byte[]>(payload, fetchedAt, accountKey);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Lecture du cache impossible pour {Dataset}", datasetKey);
            await RecoverAsync(ex, channel, accountKey, datasetKey).ConfigureAwait(false);
            return null;
        }
    }

    /// <inheritdoc />
    public async Task SaveAsync(string datasetKey, byte[] payload, DateTimeOffset fetchedAt, CancellationToken token = default)
    {
        var channel = _p4kService.SelectedP4KFile?.ChannelName;
        var accountKey = GetConnectedAccountKey();
        if (string.IsNullOrEmpty(channel) || accountKey == null)
        {
            _logger.LogInformation("Cache non enregistré pour {Dataset} : environnement ou compte inconnu", datasetKey);
            return;
        }

        try
        {
            await using var connection = await OpenAsync(token).ConfigureAwait(false);
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(token).ConfigureAwait(false);

            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT INTO GrpcDataset (Channel, AccountKey, DatasetKey, FetchedAtUtc, Format, Payload)
                    VALUES ($channel, $account, $dataset, $fetchedAt, $format, $payload)
                    ON CONFLICT (Channel, AccountKey, DatasetKey) DO UPDATE SET
                        FetchedAtUtc = excluded.FetchedAtUtc, Format = excluded.Format, Payload = excluded.Payload
                    """;
                command.Parameters.AddWithValue("$channel", channel);
                command.Parameters.AddWithValue("$account", accountKey);
                command.Parameters.AddWithValue("$dataset", datasetKey);
                command.Parameters.AddWithValue("$fetchedAt", fetchedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("$format", Fingerprint);
                command.Parameters.AddWithValue("$payload", payload);
                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }

            await using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT INTO CacheAccount (Channel, AccountKey) VALUES ($channel, $account)
                    ON CONFLICT (Channel) DO UPDATE SET AccountKey = excluded.AccountKey
                    """;
                command.Parameters.AddWithValue("$channel", channel);
                command.Parameters.AddWithValue("$account", accountKey);
                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }

            await transaction.CommitAsync(token).ConfigureAwait(false);
            _logger.LogInformation("Cache {Dataset} enregistré ({Size} octets)", datasetKey, payload.Length);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Écriture du cache impossible pour {Dataset}", datasetKey);
            await RecoverAsync(ex, channel: null, accountKey: null, datasetKey).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task InvalidateAsync(string datasetKey, CancellationToken token = default)
    {
        var channel = _p4kService.SelectedP4KFile?.ChannelName;
        if (string.IsNullOrEmpty(channel))
        {
            return;
        }

        try
        {
            await using var connection = await OpenAsync(token).ConfigureAwait(false);
            var accountKey = GetConnectedAccountKey() ?? await GetLastAccountKeyAsync(connection, channel, token).ConfigureAwait(false);
            if (accountKey != null)
            {
                await DeleteAsync(connection, channel, accountKey, datasetKey, token).ConfigureAwait(false);
                _logger.LogWarning("Cache {Dataset} illisible, supprimé : il sera recréé au prochain chargement", datasetKey);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Suppression du cache impossible pour {Dataset}", datasetKey);
            await RecoverAsync(ex, channel: null, accountKey: null, datasetKey).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<bool> ClearAsync(CancellationToken token = default)
    {
        try
        {
            await using var connection = await OpenAsync(token).ConfigureAwait(false);
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = "DELETE FROM GrpcDataset; DELETE FROM CacheAccount;";
                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }

            // Rend au disque la place des données supprimées (plusieurs Mo pour les objets).
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = "VACUUM;";
                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }

            _logger.LogInformation("Cache vidé à la demande de l'utilisateur");
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Impossible de vider le cache");
            if (IsCorruption(ex))
            {
                // Un fichier endommagé est supprimé : le cache est alors bien vide.
                await ResetFileAsync().ConfigureAwait(false);
                return !File.Exists(_databasePath);
            }

            return false;
        }
    }

    // Le geid n'est connu qu'une fois le client gRPC connecté au jeu.
    private string? GetConnectedAccountKey()
    {
        return _grpcClientService.CurrentPlayerGeid?.ToString(CultureInfo.InvariantCulture);
    }

    private static async Task<string?> GetLastAccountKeyAsync(SqliteConnection connection, string channel, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT AccountKey FROM CacheAccount WHERE Channel = $channel";
        command.Parameters.AddWithValue("$channel", channel);
        return await command.ExecuteScalarAsync(token).ConfigureAwait(false) as string;
    }

    private static async Task DeleteAsync(SqliteConnection connection, string channel, string accountKey, string datasetKey, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM GrpcDataset WHERE Channel = $channel AND AccountKey = $account AND DatasetKey = $dataset";
        command.Parameters.AddWithValue("$channel", channel);
        command.Parameters.AddWithValue("$account", accountKey);
        command.Parameters.AddWithValue("$dataset", datasetKey);
        await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
    }

    // Après une erreur : un fichier endommagé est recréé ; sinon l'entrée en cause est supprimée si elle est identifiée
    // (ex : contenu impossible à relire en tableau d'octets).
    private async Task RecoverAsync(Exception error, string? channel, string? accountKey, string datasetKey)
    {
        if (IsCorruption(error))
        {
            await ResetFileAsync().ConfigureAwait(false);
            return;
        }

        if (channel == null || accountKey == null || error is SqliteException)
        {
            // Erreur d'accès (fichier verrouillé par une autre instance…) : l'entrée n'est pas en cause.
            return;
        }

        try
        {
            await using var connection = await OpenAsync(CancellationToken.None).ConfigureAwait(false);
            await DeleteAsync(connection, channel, accountKey, datasetKey, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Suppression du cache impossible pour {Dataset}", datasetKey);
        }
    }

    private static bool IsCorruption(Exception error)
    {
        return error is SqliteException { SqliteErrorCode: SqliteCorrupt or SqliteNotADatabase };
    }

    // Le cache ne contient que des copies des données du jeu : un fichier endommagé est supprimé sans perte réelle.
    private async Task ResetFileAsync()
    {
        await _initLock.WaitAsync().ConfigureAwait(false);
        try
        {
            foreach (var path in new[] { _databasePath, _databasePath + "-wal", _databasePath + "-shm" })
            {
                File.Delete(path);
            }

            _isInitialized = false;
            _logger.LogWarning("Fichier de cache endommagé, supprimé : il sera recréé au prochain enregistrement");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Suppression du fichier de cache endommagé impossible");
        }
        finally
        {
            _initLock.Release();
        }
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken token)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(token).ConfigureAwait(false);
            await EnsureSchemaAsync(connection, token).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task EnsureSchemaAsync(SqliteConnection connection, CancellationToken token)
    {
        if (_isInitialized)
        {
            return;
        }

        await _initLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (_isInitialized)
            {
                return;
            }

            long layoutVersion;
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = "PRAGMA user_version";
                layoutVersion = (long)(await command.ExecuteScalarAsync(token).ConfigureAwait(false) ?? 0L);
            }

            await using (var command = connection.CreateCommand())
            {
                // Une autre structure de tables (version précédente ou future de StarXelem) : le cache repart de zéro.
                var dropTables = layoutVersion == LayoutVersion ? string.Empty : "DROP TABLE IF EXISTS GrpcDataset; DROP TABLE IF EXISTS CacheAccount;";
                command.CommandText = $"""
                    PRAGMA journal_mode = WAL;
                    {dropTables}
                    CREATE TABLE IF NOT EXISTS GrpcDataset (
                        Channel      TEXT NOT NULL,
                        AccountKey   TEXT NOT NULL,
                        DatasetKey   TEXT NOT NULL,
                        FetchedAtUtc TEXT NOT NULL,
                        Format       TEXT NOT NULL,
                        Payload      BLOB NOT NULL,
                        PRIMARY KEY (Channel, AccountKey, DatasetKey)
                    );
                    CREATE TABLE IF NOT EXISTS CacheAccount (
                        Channel    TEXT PRIMARY KEY,
                        AccountKey TEXT NOT NULL
                    );
                    PRAGMA user_version = {LayoutVersion};
                    DELETE FROM GrpcDataset WHERE Format <> $format;
                    """;
                command.Parameters.AddWithValue("$format", Fingerprint);
                var removed = await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                if (layoutVersion != LayoutVersion)
                {
                    _logger.LogInformation("Structure du cache recréée (version {Old} -> {New})", layoutVersion, LayoutVersion);
                }
                else if (removed > 0)
                {
                    _logger.LogInformation("{Count} entrées du cache d'un ancien format supprimées", removed);
                }
            }

            _isInitialized = true;
        }
        finally
        {
            _initLock.Release();
        }
    }
}
