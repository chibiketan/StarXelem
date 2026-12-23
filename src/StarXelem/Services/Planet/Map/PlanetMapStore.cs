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
    /// </summary>
    public const int LayoutVersion = 4;

    private const string Planet = "nyx1";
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
        var minerals = new List<PlanetMineralRecord>();
        await using (var cmd = Command(c, "SELECT Key, VersionKey, VersionLabel, Status, UpdatedUtc, Clusters, ClustersWithRule, Rocks, Error FROM Mineral WHERE Planet = $p"))
        await using (var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                minerals.Add(new PlanetMineralRecord(r.GetString(0), new PlanetGameVersion(r.GetString(1), r.GetString(2)), (PlanetMineralStatus)r.GetInt32(3),
                    DateTime.Parse(r.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
                    r.GetInt32(5), r.GetInt32(6), r.GetInt64(7), r.IsDBNull(8) ? null : r.GetString(8)));
            }
        }

        var meta = new Dictionary<string, string>();
        await using (var cmd = Command(c, "SELECT Name, Value FROM Meta WHERE Planet = $p"))
        await using (var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                meta[r.GetString(0)] = r.GetString(1);
            }
        }
        PlanetGameVersion? version = meta.TryGetValue("VersionKey", out var vk) ? new PlanetGameVersion(vk, meta.GetValueOrDefault("VersionLabel", vk)) : null;
        PlanetFrame? frame = null;
        if (meta.TryGetValue("Frame", out var f))
        {
            var v = f.Split(';');
            double D(int i) => double.Parse(v[i], CultureInfo.InvariantCulture);
            frame = new PlanetFrame(D(0), D(1), D(2), D(3), D(4), D(5), D(6), D(7),
                DateTime.Parse(v[8], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal));
        }

        var places = new List<PlanetMapPlace>();
        await using (var cmd = Command(c, "SELECT Name, Kind, IsHub, X, Y, Z FROM Place WHERE Planet = $p ORDER BY Name"))
        await using (var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                places.Add(new PlanetMapPlace(r.GetString(0), r.GetString(1), r.GetInt32(2) != 0, r.GetDouble(3), r.GetDouble(4), r.GetDouble(5)));
            }
        }

        var models = new List<PlanetMapRockModel>();
        await using (var cmd = Command(c, "SELECT ModelIndex, Name, Size, ScaleMin, ScaleMax FROM RockModel WHERE Planet = $p ORDER BY ModelIndex"))
        await using (var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                models.Add(new PlanetMapRockModel(r.GetInt32(0), r.GetString(1), r.GetDouble(2), r.GetDouble(3), r.GetDouble(4)));
            }
        }
        var infos = new List<PlanetMapMineralInfo>();
        await using (var cmd = Command(c, "SELECT Key, Signature FROM MineralInfo WHERE Planet = $p ORDER BY Key"))
        await using (var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                infos.Add(new PlanetMapMineralInfo(r.GetString(0), r.GetInt32(1)));
            }
        }
        var radius = meta.TryGetValue("Radius", out var rt) ? double.Parse(rt, CultureInfo.InvariantCulture) : 0;
        return new PlanetMapSummary(minerals, version, radius, frame, places, models, infos);
    }

    /// <inheritdoc />
    public async Task SaveContextAsync(PlanetGameVersion version, double radius, PlanetFrame frame, IReadOnlyList<PlanetMapPlace> places, IReadOnlyList<PlanetMapRockModel> models,
        IReadOnlyList<PlanetMapMineralInfo> mineralInfos, CancellationToken cancellationToken = default)
    {
        await using var c = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var tx = (SqliteTransaction)await c.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        foreach (var table in new[] { "Meta", "Place", "RockModel", "MineralInfo" })
        {
            await using var del = Command(c, $"DELETE FROM {table} WHERE Planet = $p", tx);
            await del.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        var frameText = string.Join(';', new[] { frame.CenterX, frame.CenterY, frame.CenterZ, frame.AxisX, frame.AxisY, frame.AxisZ, frame.RotationPeriodHours, frame.ThetaRefDeg }
            .Select(d => d.ToString("R", CultureInfo.InvariantCulture)).Append(frame.RefUtc.ToString("O", CultureInfo.InvariantCulture)));
        await using (var cmd = Command(c, "INSERT INTO Meta (Planet, Name, Value) VALUES ($p, $n, $v)", tx))
        {
            var n = cmd.Parameters.Add("$n", SqliteType.Text);
            var v = cmd.Parameters.Add("$v", SqliteType.Text);
            foreach (var (name, value) in new[] { ("VersionKey", version.Key), ("VersionLabel", version.Label), ("Radius", radius.ToString("R", CultureInfo.InvariantCulture)),
                         ("Frame", frameText) })
            {
                n.Value = name;
                v.Value = value;
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        await using (var cmd = Command(c, "INSERT INTO Place (Planet, Name, Kind, IsHub, X, Y, Z) VALUES ($p, $n, $k, $h, $x, $y, $z)", tx))
        {
            var n = cmd.Parameters.Add("$n", SqliteType.Text);
            var k = cmd.Parameters.Add("$k", SqliteType.Text);
            var h = cmd.Parameters.Add("$h", SqliteType.Integer);
            var x = cmd.Parameters.Add("$x", SqliteType.Real);
            var y = cmd.Parameters.Add("$y", SqliteType.Real);
            var z = cmd.Parameters.Add("$z", SqliteType.Real);
            foreach (var place in places)
            {
                n.Value = place.Name;
                k.Value = place.Kind;
                h.Value = place.IsHub ? 1 : 0;
                x.Value = place.X;
                y.Value = place.Y;
                z.Value = place.Z;
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        await using (var cmd = Command(c, "INSERT INTO RockModel (Planet, ModelIndex, Name, Size, ScaleMin, ScaleMax) VALUES ($p, $i, $n, $s, $a, $b)", tx))
        {
            var i = cmd.Parameters.Add("$i", SqliteType.Integer);
            var n = cmd.Parameters.Add("$n", SqliteType.Text);
            var s = cmd.Parameters.Add("$s", SqliteType.Real);
            var a = cmd.Parameters.Add("$a", SqliteType.Real);
            var b = cmd.Parameters.Add("$b", SqliteType.Real);
            foreach (var m in models)
            {
                i.Value = m.Index;
                n.Value = m.Name;
                s.Value = m.Size;
                a.Value = m.RandomScaleMin;
                b.Value = m.RandomScaleMax;
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        await using (var cmd = Command(c, "INSERT INTO MineralInfo (Planet, Key, Signature) VALUES ($p, $k, $s)", tx))
        {
            var k = cmd.Parameters.Add("$k", SqliteType.Text);
            var s = cmd.Parameters.Add("$s", SqliteType.Integer);
            foreach (var info in mineralInfos)
            {
                k.Value = info.Key;
                s.Value = info.Signature;
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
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
        await using (var cmd = Command(c, """
            INSERT INTO Cluster (Planet, Mineral, Face, Cx, Cy, X, Y, Z, Latitude, Longitude, Altitude, Rocks, RocksWithRule, Slope, DrawRatio, Confidence, Models, ModelsWithRule)
            VALUES ($p, $m, $f, $cx, $cy, $x, $y, $z, $lat, $lon, $alt, $n, $nr, $slope, $ratio, $conf, $models, $modelsr)
            """, tx))
        {
            cmd.Parameters.AddWithValue("$m", record.Key);
            var f = cmd.Parameters.Add("$f", SqliteType.Integer);
            var cx = cmd.Parameters.Add("$cx", SqliteType.Integer);
            var cy = cmd.Parameters.Add("$cy", SqliteType.Integer);
            var x = cmd.Parameters.Add("$x", SqliteType.Real);
            var y = cmd.Parameters.Add("$y", SqliteType.Real);
            var z = cmd.Parameters.Add("$z", SqliteType.Real);
            var lat = cmd.Parameters.Add("$lat", SqliteType.Real);
            var lon = cmd.Parameters.Add("$lon", SqliteType.Real);
            var alt = cmd.Parameters.Add("$alt", SqliteType.Real);
            var n = cmd.Parameters.Add("$n", SqliteType.Integer);
            var nr = cmd.Parameters.Add("$nr", SqliteType.Integer);
            var slope = cmd.Parameters.Add("$slope", SqliteType.Real);
            var ratio = cmd.Parameters.Add("$ratio", SqliteType.Real);
            var conf = cmd.Parameters.Add("$conf", SqliteType.Integer);
            var models = cmd.Parameters.Add("$models", SqliteType.Text);
            var modelsr = cmd.Parameters.Add("$modelsr", SqliteType.Text);
            foreach (var k in clusters)
            {
                f.Value = k.Face;
                cx.Value = k.Cx;
                cy.Value = k.Cy;
                x.Value = k.X;
                y.Value = k.Y;
                z.Value = k.Z;
                lat.Value = k.Latitude;
                lon.Value = k.Longitude;
                alt.Value = k.Altitude;
                n.Value = k.Rocks;
                nr.Value = k.RocksWithRule;
                slope.Value = k.SlopeDeg;
                ratio.Value = k.DrawRatio;
                conf.Value = (int)k.Confidence;
                models.Value = string.Join(',', k.Models);
                modelsr.Value = string.Join(',', k.ModelsWithRule);
                await cmd.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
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
        await using var cmd = Command(c, """
            SELECT Face, Cx, Cy, X, Y, Z, Latitude, Longitude, Altitude, Rocks, RocksWithRule, Slope, DrawRatio, Confidence, Models, ModelsWithRule
            FROM Cluster WHERE Planet = $p AND Mineral = $m
            """);
        cmd.Parameters.AddWithValue("$m", mineral);
        var result = new List<PlanetMapCluster>();
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(new PlanetMapCluster(mineral, (byte)r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetDouble(3), r.GetDouble(4), r.GetDouble(5),
                r.GetDouble(6), r.GetDouble(7), r.GetDouble(8), r.GetInt32(9), r.GetInt32(10), r.GetDouble(11), r.GetDouble(12),
                (PlanetRockConfidence)r.GetInt32(13), ParseInts(r.GetString(14)), ParseInts(r.GetString(15))));
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, int>> CountClustersAsync(PlanetClusterFilter filter, CancellationToken cancellationToken = default)
    {
        await using var c = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var cmd = Command(c, "");
        var n = filter.ApplyRule ? "RocksWithRule" : "Rocks";
        var models = filter.ApplyRule ? "ModelsWithRule" : "Models";
        var where = new List<string> { "Planet = $p", $"{n} > 0" };
        if (filter.Confidences.Count > 0)
        {
            where.Add($"Confidence IN ({string.Join(',', filter.Confidences.Select(x => ((int)x).ToString(CultureInfo.InvariantCulture)))})");
        }
        if (filter.MinRocks is { } a)
        {
            where.Add($"{n} >= {a.ToString(CultureInfo.InvariantCulture)}");
        }
        if (filter.MaxRocks is { } b)
        {
            where.Add($"{n} <= {b.ToString(CultureInfo.InvariantCulture)}");
        }
        if (filter.MinSlope is { } s0)
        {
            where.Add("Slope >= $s0");
            cmd.Parameters.AddWithValue("$s0", s0);
        }
        if (filter.MaxSlope is { } s1)
        {
            where.Add("Slope <= $s1");
            cmd.Parameters.AddWithValue("$s1", s1);
        }
        if (filter.Certainties.Count == 1)
        {
            where.Add(filter.Certainties.Contains(PlanetRuleCertainty.Sure) ? "(Rocks > 0 AND RocksWithRule > 0)" : "NOT (Rocks > 0 AND RocksWithRule > 0)");
        }
        if (filter.ModelIndices.Count > 0)
        {
            where.Add("(" + string.Join(" OR ", filter.ModelIndices.Select(i =>
                $"(',' || {models} || ',') LIKE '%,{i.ToString(CultureInfo.InvariantCulture)},%'")) + ")");
        }
        cmd.CommandText = $"SELECT Mineral, COUNT(*) FROM Cluster WHERE {string.Join(" AND ", where)} GROUP BY Mineral";
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await r.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result[r.GetString(0)] = r.GetInt32(1);
        }
        return result;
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
                Models TEXT NOT NULL, ModelsWithRule TEXT NOT NULL, PRIMARY KEY (Planet, Mineral, Face, Cx, Cy)) WITHOUT ROWID;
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

/// <summary>Mode conception : base vide en mémoire.</summary>
public sealed class DesignPlanetMapStore : IPlanetMapStore
{
    public Task<PlanetMapSummary> GetSummaryAsync(CancellationToken cancellationToken = default) => Task.FromResult(PlanetMapSummary.Empty);

    public Task SaveContextAsync(PlanetGameVersion version, double radius, PlanetFrame frame, IReadOnlyList<PlanetMapPlace> places, IReadOnlyList<PlanetMapRockModel> models,
        IReadOnlyList<PlanetMapMineralInfo> mineralInfos, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SaveMineralAsync(PlanetMineralRecord record, IReadOnlyList<PlanetMapCluster> clusters, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task MarkMineralAsync(PlanetMineralRecord record, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<IReadOnlyList<PlanetMapCluster>> GetClustersAsync(string mineral, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PlanetMapCluster>>([]);

    public Task<IReadOnlyDictionary<string, int>> CountClustersAsync(PlanetClusterFilter filter, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, int>>(new Dictionary<string, int>());
}
