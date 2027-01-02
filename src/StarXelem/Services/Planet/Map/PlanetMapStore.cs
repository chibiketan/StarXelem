using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace StarXelem.Services.Planet.Map;

/// <summary>
/// Base SQLite de la carte. Une structure de tables d'une autre version (<see cref="LayoutVersion"/>) est recréée vide ; un fichier qui n'est
/// plus une base lisible est supprimé puis recréé. Dans les deux cas, la carte redemande le calcul.
/// </summary>
public sealed class PlanetMapStore : IPlanetMapStore
{
    /// <summary>
    /// Version de la structure des tables (<c>PRAGMA user_version</c>), à augmenter aussi quand le calcul des rochers change : la version du jeu ne
    /// suffit pas à voir qu'une liste enregistrée est périmée. 3 : latitude calculée comme le jeu (<see cref="PlanetTerrain.GameUv"/>).
    /// 4 : cartes de géologie et de sol au pixel le plus proche, étiquettes de biome au coin de la tuile de 122 m.
    /// 5 : sol global lu au bon endroit, palette et arrondis des textures du jeu. 6 : points recalés, coordonnées en double, relief et inclinaison du sol.
    /// 7 : SCU du plus gros rocher de chaque amas ; à augmenter aussi quand les SCU d'un modèle changent dans <see cref="PlanetRockScu"/>.
    /// </summary>
    public const int LayoutVersion = 7;

    private const string Planet = "nyx1";
    private const string MetaVersionKey = "VersionKey";
    private const string MetaVersionLabel = "VersionLabel";
    private const string MetaRadius = "Radius";
    private const string MetaFrame = "Frame";
    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    private readonly ILogger<PlanetMapStore> _logger;
    private readonly string _path;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private bool _initialized;

    /// <summary>Base dans le dossier de données local de l'application.</summary>
    public PlanetMapStore(ILogger<PlanetMapStore> logger)
        : this(logger, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarXelem", "planets.db"))
    {
    }

    /// <summary>Base dans le fichier indiqué.</summary>
    public PlanetMapStore(ILogger<PlanetMapStore> logger, string path)
    {
        _logger = logger;
        _path = path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
    }

    /// <inheritdoc />
    public async Task<PlanetMapSummary> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        await using var c = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var minerals = await QueryAsync(c, "SELECT Key, VersionKey, VersionLabel, Status, UpdatedUtc, Clusters, ClustersWithRule, Rocks, Error FROM Mineral WHERE Planet = $p",
            r => new PlanetMineralRecord(r.GetString(0), new PlanetGameVersion(r.GetString(1), r.GetString(2)), (PlanetMineralStatus)r.GetInt32(3), ParseUtc(r.GetString(4)),
                r.GetInt32(5), r.GetInt32(6), r.GetInt64(7), r.IsDBNull(8) ? null : r.GetString(8)), cancellationToken).ConfigureAwait(false);
        var places = await QueryAsync(c, "SELECT Name, Kind, IsHub, X, Y, Z FROM Place WHERE Planet = $p ORDER BY Name",
            r => new PlanetMapPlace(r.GetString(0), r.GetString(1), r.GetInt32(2) != 0, r.GetDouble(3), r.GetDouble(4), r.GetDouble(5)), cancellationToken).ConfigureAwait(false);
        var models = await QueryAsync(c, "SELECT ModelIndex, Name, Size, ScaleMin, ScaleMax FROM RockModel WHERE Planet = $p ORDER BY ModelIndex",
            r => new PlanetMapRockModel(r.GetInt32(0), r.GetString(1), r.GetDouble(2), r.GetDouble(3), r.GetDouble(4)), cancellationToken).ConfigureAwait(false);
        var infos = await QueryAsync(c, "SELECT Key, Signature FROM MineralInfo WHERE Planet = $p ORDER BY Key",
            r => new PlanetMapMineralInfo(r.GetString(0), r.GetInt32(1)), cancellationToken).ConfigureAwait(false);

        var meta = (await QueryAsync(c, "SELECT Name, Value FROM Meta WHERE Planet = $p", r => (Name: r.GetString(0), Value: r.GetString(1)), cancellationToken)
            .ConfigureAwait(false)).ToDictionary(m => m.Name, m => m.Value);
        var version = meta.TryGetValue(MetaVersionKey, out var key) ? new PlanetGameVersion(key, meta.GetValueOrDefault(MetaVersionLabel, key)) : null;
        var frame = meta.TryGetValue(MetaFrame, out var frameText) ? ParseFrame(frameText) : null;
        var radius = meta.TryGetValue(MetaRadius, out var radiusText) ? double.Parse(radiusText, CultureInfo.InvariantCulture) : 0;
        return new PlanetMapSummary(minerals, version, radius, frame, places, models, infos);
    }

    /// <inheritdoc />
    public async Task SaveContextAsync(PlanetMapContext context, CancellationToken cancellationToken = default)
    {
        var (version, radius, frame, places, models, mineralInfos) = context;
        await using var c = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        foreach (var table in new[] { "Meta", "Place", "RockModel", "MineralInfo" })
        {
            await using var delete = Command(c, $"DELETE FROM {table} WHERE Planet = $p", tx);
            await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        (string Name, string Value)[] meta =
        [
            (MetaVersionKey, version.Key), (MetaVersionLabel, version.Label), (MetaRadius, radius.ToString("R", CultureInfo.InvariantCulture)), (MetaFrame, FormatFrame(frame)),
        ];
        await InsertAsync(c, tx, "Meta", ["Name", "Value"], meta, m => [m.Name, m.Value], cancellationToken).ConfigureAwait(false);
        await InsertAsync(c, tx, "Place", ["Name", "Kind", "IsHub", "X", "Y", "Z"], places, p => [p.Name, p.Kind, p.IsHub ? 1 : 0, p.X, p.Y, p.Z], cancellationToken)
            .ConfigureAwait(false);
        await InsertAsync(c, tx, "RockModel", ["ModelIndex", "Name", "Size", "ScaleMin", "ScaleMax"], models,
            m => [m.Index, m.Name, m.Size, m.RandomScaleMin, m.RandomScaleMax], cancellationToken).ConfigureAwait(false);
        await InsertAsync(c, tx, "MineralInfo", ["Key", "Signature"], mineralInfos, i => [i.Key, i.Signature], cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task SaveMineralAsync(PlanetMineralRecord record, IReadOnlyList<PlanetMapCluster> clusters, CancellationToken cancellationToken = default)
    {
        await using var c = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (var del = Command(c, "DELETE FROM Cluster WHERE Planet = $p AND Mineral = $m", tx))
        {
            del.Parameters.AddWithValue("$m", record.Key);
            await del.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        await InsertAsync(c, tx, "Cluster",
            ["Mineral", "Face", "Cx", "Cy", "X", "Y", "Z", "Latitude", "Longitude", "Altitude", "Rocks", "RocksWithRule", "Slope", "DrawRatio", "Confidence", "Models", "ModelsWithRule",
                "LargestScu", "LargestScuWithRule"],
            clusters,
            k => [record.Key, k.Face, k.Cx, k.Cy, k.X, k.Y, k.Z, k.Latitude, k.Longitude, k.Altitude, k.Rocks, k.RocksWithRule, k.SlopeDeg, k.DrawRatio, (int)k.Confidence,
                string.Join(',', k.Models), string.Join(',', k.ModelsWithRule), k.LargestScu, k.LargestScuWithRule],
            cancellationToken).ConfigureAwait(false);
        await UpsertMineralAsync(c, tx, record, cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task MarkMineralAsync(PlanetMineralRecord record, CancellationToken cancellationToken = default)
    {
        await using var c = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await UpsertMineralAsync(c, tx, record, cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PlanetMapCluster>> GetClustersAsync(string mineral, CancellationToken cancellationToken = default)
    {
        await using var c = await OpenAsync(cancellationToken).ConfigureAwait(false);
        return await QueryAsync(c, """
            SELECT Face, Cx, Cy, X, Y, Z, Latitude, Longitude, Altitude, Rocks, RocksWithRule, Slope, DrawRatio, Confidence, Models, ModelsWithRule, LargestScu, LargestScuWithRule
            FROM Cluster WHERE Planet = $p AND Mineral = $m
            """, r => new PlanetMapCluster(mineral, (byte)r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetDouble(3), r.GetDouble(4), r.GetDouble(5),
                r.GetDouble(6), r.GetDouble(7), r.GetDouble(8), r.GetInt32(9), r.GetInt32(10), r.GetDouble(11), r.GetDouble(12),
                (PlanetRockConfidence)r.GetInt32(13), ParseInts(r.GetString(14)), ParseInts(r.GetString(15)), r.GetDouble(16), r.GetDouble(17)), cancellationToken, ("$m", mineral)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, int>> CountClustersAsync(PlanetClusterFilter filter, CancellationToken cancellationToken = default)
    {
        await using var c = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var (where, parameters) = ToSql(filter);
        var counts = await QueryAsync(c, $"SELECT Mineral, COUNT(*) FROM Cluster WHERE {where} GROUP BY Mineral", r => (Mineral: r.GetString(0), Count: r.GetInt32(1)),
            cancellationToken, parameters).ConfigureAwait(false);
        return counts.ToDictionary(x => x.Mineral, x => x.Count, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Condition SQL du filtre sur la table Cluster, avec ses paramètres.</summary>
    private static (string Where, (string Name, object Value)[] Parameters) ToSql(PlanetClusterFilter filter)
    {
        var rocks = filter.ApplyRule ? "RocksWithRule" : "Rocks";
        var scu = filter.ApplyRule ? "LargestScuWithRule" : "LargestScu";
        var where = new List<string> { "Planet = $p", $"{rocks} > 0" };
        var parameters = new List<(string, object)>();
        if (filter.Confidences.Count > 0)
        {
            where.Add($"Confidence IN ({string.Join(',', filter.Confidences.Select(x => Text((int)x)))})");
        }
        if (filter.MinRocks is { } minRocks)
        {
            where.Add($"{rocks} >= {Text(minRocks)}");
        }
        if (filter.MaxRocks is { } maxRocks)
        {
            where.Add($"{rocks} <= {Text(maxRocks)}");
        }
        if (filter.MinSlope is { } minSlope)
        {
            where.Add("Slope >= $s0");
            parameters.Add(("$s0", minSlope));
        }
        if (filter.MaxSlope is { } maxSlope)
        {
            where.Add("Slope <= $s1");
            parameters.Add(("$s1", maxSlope));
        }
        if (filter.Certainties.Count == 1)
        {
            where.Add(filter.Certainties.Contains(PlanetRuleCertainty.Sure) ? "(Rocks > 0 AND RocksWithRule > 0)" : "NOT (Rocks > 0 AND RocksWithRule > 0)");
        }
        if (filter.MinScu is not null || filter.MaxScu is not null)
        {
            var gems = filter.GemMinerals.Select((m, i) => (Name: $"$g{Text(i)}", Value: (object)m)).ToList();
            where.Add($"({scu} BETWEEN $u0 AND $u1 OR Mineral IN ({string.Join(',', gems.Select(g => g.Name))}))");
            parameters.Add(("$u0", filter.MinScu ?? 0));
            parameters.Add(("$u1", filter.MaxScu ?? double.MaxValue));
            parameters.AddRange(gems);
        }
        return (string.Join(" AND ", where), parameters.ToArray());

        static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
    }

    private static DateTime ParseUtc(string text) =>
        DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    /// <summary>Huit nombres puis la date de référence, séparés par des points-virgules.</summary>
    private static string FormatFrame(PlanetFrame frame) => string.Join(';',
        new[] { frame.CenterX, frame.CenterY, frame.CenterZ, frame.AxisX, frame.AxisY, frame.AxisZ, frame.RotationPeriodHours, frame.ThetaRefDeg }
            .Select(d => d.ToString("R", CultureInfo.InvariantCulture)).Append(frame.RefUtc.ToString("O", CultureInfo.InvariantCulture)));

    private static PlanetFrame ParseFrame(string text)
    {
        var parts = text.Split(';');
        var v = parts[..8].Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        return new PlanetFrame(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], ParseUtc(parts[8]));
    }

    private static int[] ParseInts(string text) =>
        text.Length == 0 ? [] : text.Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();

    private static async Task UpsertMineralAsync(SqliteConnection c, SqliteTransaction tx, PlanetMineralRecord record, CancellationToken cancellationToken)
    {
        await using var cmd = Command(c, """
            INSERT INTO Mineral (Planet, Key, VersionKey, VersionLabel, Status, UpdatedUtc, Clusters, ClustersWithRule, Rocks, Error)
            VALUES ($p, $k, $vk, $vl, $s, $u, $c, $cr, $r, $e)
            ON CONFLICT (Planet, Key) DO UPDATE SET VersionKey = $vk, VersionLabel = $vl, Status = $s, UpdatedUtc = $u, Clusters = $c,
                ClustersWithRule = $cr, Rocks = $r, Error = $e
            """, tx);
        cmd.Parameters.AddWithValue("$k", record.Key);
        cmd.Parameters.AddWithValue("$vk", record.GameVersion.Key);
        cmd.Parameters.AddWithValue("$vl", record.GameVersion.Label);
        cmd.Parameters.AddWithValue("$s", (int)record.Status);
        cmd.Parameters.AddWithValue("$u", record.UpdatedUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$c", record.Clusters);
        cmd.Parameters.AddWithValue("$cr", record.ClustersWithRule);
        cmd.Parameters.AddWithValue("$r", record.Rocks);
        cmd.Parameters.AddWithValue("$e", (object?)record.Error ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Lignes d'une requête ; <c>$p</c> est la planète.</summary>
    private static async Task<List<T>> QueryAsync<T>(SqliteConnection c, string sql, Func<SqliteDataReader, T> read, CancellationToken cancellationToken,
        params (string Name, object Value)[] parameters)
    {
        await using var cmd = Command(c, sql);
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value);
        }
        var result = new List<T>();
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(read(reader));
        }
        return result;
    }

    /// <summary>Ajoute une ligne par élément, avec une seule commande préparée.</summary>
    /// <param name="columns">Colonnes sans la planète, dans l'ordre des valeurs de <paramref name="values"/>.</param>
    private static async Task InsertAsync<T>(SqliteConnection c, SqliteTransaction tx, string table, string[] columns, IEnumerable<T> items, Func<T, object[]> values,
        CancellationToken cancellationToken)
    {
        await using var cmd = Command(c, $"INSERT INTO {table} (Planet, {string.Join(", ", columns)}) VALUES ($p, {string.Join(", ", columns.Select(n => "$" + n))})", tx);
        var parameters = columns.Select(n => cmd.Parameters.Add(new SqliteParameter { ParameterName = "$" + n })).ToArray();
        foreach (var item in items)
        {
            var row = values(item);
            for (var i = 0; i < parameters.Length; i++)
            {
                parameters[i].Value = row[i];
            }
            await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static SqliteCommand Command(SqliteConnection c, string sql, SqliteTransaction? tx = null)
    {
        var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$p", Planet);
        return cmd;
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        if (!_initialized)
        {
            await _initLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!_initialized)
                {
                    await InitializeAsync(cancellationToken).ConfigureAwait(false);
                    _initialized = true;
                }
            }
            finally
            {
                _initLock.Release();
            }
        }
        var c = new SqliteConnection(_connectionString);
        await c.OpenAsync(cancellationToken).ConfigureAwait(false);
        return c;
    }

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await CreateAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqliteException e) when (e.SqliteErrorCode is SqliteCorrupt or SqliteNotADatabase)
        {
            _logger.LogWarning(e, "Base de la carte illisible, recréée : {Path}", _path);
            SqliteConnection.ClearAllPools();
            File.Delete(_path);
            await CreateAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task CreateAsync(CancellationToken cancellationToken)
    {
        await using var c = new SqliteConnection(_connectionString);
        await c.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using (var check = c.CreateCommand())
        {
            check.CommandText = "PRAGMA user_version";
            var version = Convert.ToInt32(await check.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
            if (version != LayoutVersion)
            {
                if (version != 0)
                {
                    _logger.LogInformation("Structure de la base de la carte en version {Old}, recréée en {New}", version, LayoutVersion);
                }
                check.CommandText = """
                    DROP TABLE IF EXISTS Meta; DROP TABLE IF EXISTS Mineral; DROP TABLE IF EXISTS Cluster; DROP TABLE IF EXISTS Place; DROP TABLE IF EXISTS RockModel;
                    DROP TABLE IF EXISTS MineralInfo;
                    """;
                await check.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        await using var create = c.CreateCommand();
        create.CommandText = $"""
            CREATE TABLE IF NOT EXISTS Meta (Planet TEXT NOT NULL, Name TEXT NOT NULL, Value TEXT NOT NULL, PRIMARY KEY (Planet, Name));
            CREATE TABLE IF NOT EXISTS Mineral (Planet TEXT NOT NULL, Key TEXT NOT NULL, VersionKey TEXT NOT NULL, VersionLabel TEXT NOT NULL,
                Status INTEGER NOT NULL, UpdatedUtc TEXT NOT NULL, Clusters INTEGER NOT NULL, ClustersWithRule INTEGER NOT NULL, Rocks INTEGER NOT NULL,
                Error TEXT, PRIMARY KEY (Planet, Key));
            CREATE TABLE IF NOT EXISTS Cluster (Planet TEXT NOT NULL, Mineral TEXT NOT NULL, Face INTEGER NOT NULL, Cx INTEGER NOT NULL, Cy INTEGER NOT NULL,
                X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL, Latitude REAL NOT NULL, Longitude REAL NOT NULL, Altitude REAL NOT NULL,
                Rocks INTEGER NOT NULL, RocksWithRule INTEGER NOT NULL, Slope REAL NOT NULL, DrawRatio REAL NOT NULL, Confidence INTEGER NOT NULL,
                Models TEXT NOT NULL, ModelsWithRule TEXT NOT NULL, LargestScu REAL NOT NULL, LargestScuWithRule REAL NOT NULL,
                PRIMARY KEY (Planet, Mineral, Face, Cx, Cy)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS Place (Planet TEXT NOT NULL, Name TEXT NOT NULL, Kind TEXT NOT NULL, IsHub INTEGER NOT NULL,
                X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL);
            CREATE TABLE IF NOT EXISTS RockModel (Planet TEXT NOT NULL, ModelIndex INTEGER NOT NULL, Name TEXT NOT NULL, Size REAL NOT NULL,
                ScaleMin REAL NOT NULL, ScaleMax REAL NOT NULL, PRIMARY KEY (Planet, ModelIndex));
            CREATE TABLE IF NOT EXISTS MineralInfo (Planet TEXT NOT NULL, Key TEXT NOT NULL, Signature INTEGER NOT NULL, PRIMARY KEY (Planet, Key));
            PRAGMA user_version = {LayoutVersion};
            """;
        await create.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
