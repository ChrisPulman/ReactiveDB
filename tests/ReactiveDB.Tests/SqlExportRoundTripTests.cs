// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares the definitions, rows and constraints of whole databases with their exported and imported copies.</summary>
public sealed class SqlExportRoundTripTests
{
    /// <summary>Import statement.</summary>
    private const string Import = "IMPORT DATABASE 'out'";

    /// <summary>Data format that stores every type.</summary>
    private const string Json = "json";

    /// <summary>Text format without nested values.</summary>
    private const string Csv = "csv";

    /// <summary>Typed binary format.</summary>
    private const string Parquet = "parquet";

    /// <summary>Reads the usual table.</summary>
    private const string AllRows = "SELECT * FROM t";

    /// <summary>Separates the statements that the copy must reject.</summary>
    private const char Next = '|';

    /// <summary>Catalogs whose definitions, rows and constraints are compared.</summary>
    /// <returns>Setup script, query and statements that violate a constraint.</returns>
    public static IEnumerable<(string Setup, string Query, string Rejected)> Catalogs()
    {
        yield return (
            "CREATE TABLE t (a INTEGER, b VARCHAR, gone DATE); CREATE UNIQUE INDEX one ON t (a, lower(b)); CREATE UNIQUE INDEX some ON t (b) WHERE gone IS NULL; "
                + "CREATE INDEX plain ON t (a, upper(b)); "
            + "INSERT INTO t VALUES (1, 'X', NULL), (6, 'y', DATE '2026-01-01'), (NULL, NULL, NULL)",
            AllRows,
            "INSERT INTO t VALUES (1, 'x', DATE '2026-01-01')|INSERT INTO t VALUES (7, 'X', NULL)");
        yield return (
            "CREATE TABLE t (id INTEGER PRIMARY KEY, name VARCHAR); CREATE INDEX words ON t (name COLLATE nocase); INSERT INTO t VALUES (1, 'Ann'), (2, 'ann')",
            "SELECT id FROM t WHERE name COLLATE nocase = 'ANN' ORDER BY id",
            "INSERT INTO t VALUES (1, 'other')");
        yield return (
            "CREATE TABLE p (a INTEGER, b INTEGER, PRIMARY KEY (a, b)); CREATE TABLE c (x INTEGER, y INTEGER, FOREIGN KEY (x, y) REFERENCES p (a, b)); INSERT INTO p VALUES (1, 2); "
                + "INSERT INTO c VALUES (1, 2), (NULL, 9)",
            "SELECT * FROM c",
            "INSERT INTO c VALUES (2, 1)|DELETE FROM p");
        yield return (
            "CREATE TABLE node (id INTEGER PRIMARY KEY, up INTEGER REFERENCES node(id)); INSERT INTO node VALUES (1, NULL), (2, 1), (3, 3)",
            "SELECT * FROM node",
            "INSERT INTO node VALUES (4, 9)|DELETE FROM node WHERE id = 1");
        yield return (
            "CREATE TABLE a (id INTEGER PRIMARY KEY, other INTEGER); CREATE TABLE b (id INTEGER PRIMARY KEY, other INTEGER REFERENCES a(id)); INSERT INTO a VALUES (1, NULL); "
                + "INSERT INTO b VALUES (2, 1); "
            + "ALTER TABLE a ADD FOREIGN KEY (other) REFERENCES b(id); UPDATE a SET other = 2",
            "SELECT a.id AS a, b.id AS b FROM a JOIN b ON a.other = b.id AND b.other = a.id",
            "INSERT INTO a VALUES (3, 9)|INSERT INTO b VALUES (3, 9)");
        yield return (
            "CREATE TABLE t (id INTEGER, n INTEGER NOT NULL CHECK (n > 0), twice INTEGER GENERATED ALWAYS AS (n * 2), CHECK (id < n)); INSERT INTO t (id, n) VALUES (1, 5)",
            AllRows,
            "INSERT INTO t (id, n) VALUES (1, NULL)|INSERT INTO t (id, n) VALUES (-5, 0)|INSERT INTO t (id, n) VALUES (9, 3)");
        yield return (
            "CREATE SEQUENCE down START WITH 10 INCREMENT BY -2 MINVALUE -10 MAXVALUE 10; CREATE TABLE t (id BIGINT DEFAULT nextval('down'), v VARCHAR DEFAULT 'a;''b'); "
                + "INSERT INTO t (v) VALUES ('x'); INSERT INTO t (v) VALUES ('y')",
            AllRows,
            "INSERT INTO t VALUES ('wrong', 'x')");
        yield return (
            "CREATE TABLE t (i INTEGER); INSERT INTO t VALUES (1), (2); CREATE VIEW z AS SELECT i AS n FROM t; CREATE VIEW m AS SELECT n + 1 AS n FROM z; "
                + "CREATE VIEW a (total) AS SELECT sum(n) FROM m; "
            + "CREATE VIEW later AS WITH base AS (SELECT total FROM a) SELECT /* kept */ total FROM base -- end",
            "SELECT total FROM later",
            "CREATE VIEW a AS SELECT 1 AS one");
        yield return (
            "CREATE SCHEMA \"Sales Dept\"; CREATE TABLE \"Sales Dept\".\"order\" (\"Id No\" INTEGER PRIMARY KEY, \"größe\" VARCHAR); INSERT INTO \"Sales Dept\".\"order\" VALUES (1, 'ü'); "
            + "CREATE SCHEMA other; CREATE MACRO other.pick(x, y := 1) AS TABLE SELECT \"größe\" AS v FROM \"Sales Dept\".\"order\" WHERE \"Id No\" = x * y; "
            + "CREATE VIEW named AS SELECT v FROM other.pick(1)",
            "SELECT v FROM named",
            "INSERT INTO \"Sales Dept\".\"order\" VALUES (1, 'again')");
        yield return (
            "CREATE TYPE mood AS ENUM ('low', 'it''s'); CREATE TYPE amount AS DECIMAL(9, 3); CREATE TABLE t (m mood, a amount); INSERT INTO t VALUES ('it''s', 1.5), (NULL, NULL)",
            AllRows,
            "INSERT INTO t VALUES ('high', 1)");
    }

    /// <summary>Catalogs without rows, and with views whose columns depend on the rows.</summary>
    /// <returns>Setup script, query and statements that violate a constraint.</returns>
    public static IEnumerable<(string Setup, string Query, string Rejected)> SpecialCatalogs()
    {
        yield return ("CREATE TABLE empty (id INTEGER PRIMARY KEY, text VARCHAR)", "SELECT count(*) AS n FROM empty", "INSERT INTO empty VALUES (NULL, 'x')");
        const string pivots =
            """
            CREATE TABLE sales (region VARCHAR, kind VARCHAR, n INTEGER);
            INSERT INTO sales VALUES ('n', 'a', 1), ('n', 'b', 2);
            CREATE VIEW wide AS PIVOT sales ON kind USING sum(n) GROUP BY region;
            CREATE VIEW a_reader AS SELECT * FROM wide;
            CREATE VIEW b_labels (r, x, y) AS SELECT * FROM a_reader;
            CREATE VIEW a_member AS SELECT n FROM sales WHERE EXISTS (SELECT * FROM b_labels);
            """;
        const string taken = "CREATE VIEW wide AS SELECT 1 AS one";
        yield return (pivots, "SELECT * FROM wide", taken);
        yield return (pivots, "SELECT r, x, y FROM b_labels", taken);
        yield return (pivots, "SELECT n FROM a_member", taken);
    }

    /// <summary>A copy has the same objects, accepts the same queries and enforces the same constraints.</summary>
    /// <param name="setup">Catalog.</param>
    /// <param name="query">Rows to compare.</param>
    /// <param name="rejected">Statements that violate a constraint.</param>
    /// <returns>Completion.</returns>
    [Test]
    [MethodDataSource(nameof(Catalogs))]
    [MethodDataSource(nameof(SpecialCatalogs))]
    public async Task CatalogsSurvive(string setup, string query, string rejected)
    {
        foreach (var format in new[] { Json, Csv, Parquet })
        {
            using var root = new TransferRoot();
            await SqlCatalogTestHelpers.SetupAsync(root.Database, setup);
            var copy = await CopyAsync(root, format);
            await Assert.That(await TransferRoot.RowsAsync(copy.Current, query)).IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, query));
            foreach (var statement in rejected.Split(Next))
            {
                await Assert.That(async () => await copy.ExecuteSqlAsync(statement, CancellationToken.None)).ThrowsException();
            }
        }
    }

    /// <summary>Values of every scalar type and at the edges of their ranges are the same in the copy.</summary>
    /// <param name="format">Data format.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(Json)]
    [Arguments(Csv)]
    [Arguments(Parquet)]
    public async Task ScalarValuesSurvive(string format)
    {
        const string setup = """
            CREATE TABLE v (id INTEGER, d DOUBLE, f FLOAT, e DECIMAL(38, 10), t VARCHAR, z TIMESTAMPTZ, s TIMESTAMP, day DATE, clock TIME, u UUID, b BLOB, o BOOLEAN);
            INSERT INTO v VALUES
                (1, 'NaN', 'NaN', 9999999999999999999999999999.9999999999, '', '2026-03-29 02:30:00+02',
                '2026-01-02 03:04:05.123456', '0001-01-01', '23:59:59.999999', '00000000-0000-0000-0000-000000000001', '\x00\xFF', true),
                (2, 'Infinity', '-Infinity', -9999999999999999999999999999.9999999999, 'NULL', '1969-12-31 23:59:59.999999-11', '1900-01-01 00:00:00', '9999-12-31', '00:00:00', NULL, '', false),
                (3, '-0', '-0', 0, 'a,"b"' || chr(10) || ' ü ', NULL, NULL, NULL, NULL, NULL, NULL, NULL),
                (NULL, 5e-324, 1.17549435e-38, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL)
            """;
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, setup);
        _ = await root.ExecuteAsync("SET TimeZone = 'Asia/Tokyo'");
        var copy = root.Create();
        _ = await root.ExecuteAsync($"EXPORT DATABASE 'out' (FORMAT {format})");
        _ = await copy.ExecuteSqlAsync(Import, CancellationToken.None);
        await Assert.That(string.Join('\n', await TransferRoot.RowsAsync(copy.Current, "SELECT * EXCLUDE (z), epoch_us(z) AS z FROM v")))
            .IsEqualTo(string.Join('\n', await TransferRoot.RowsAsync(root.Database.Current, "SELECT * EXCLUDE (z), epoch_us(z) AS z FROM v")));
        var zero = await copy.Current.QuerySql("SELECT d, f FROM v WHERE id = 3", CancellationToken.None).FirstAsync();
        await Assert.That(double.IsNegative((double)zero["d"]!) && float.IsNegative((float)zero["f"]!)).IsTrue();
    }

    /// <summary>Lists, structures, unions and maps come back with their types, also when a map has composite keys.</summary>
    /// <param name="type">Column type.</param>
    /// <param name="value">Value.</param>
    /// <param name="version">Manifest version of the export.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("DOUBLE[]", "['-0', 'NaN', NULL]", 1)]
    [Arguments("STRUCT(a INTEGER[2], b STRUCT(c VARCHAR))[]", "[{'a': [1, 2], 'b': {'c': 'x'}}, NULL]", 1)]
    [Arguments("UNION(n HUGEINT, s VARCHAR)", "union_value(n := '170141183460469231731687303715884105727'::HUGEINT)", 1)]
    [Arguments("MAP(VARCHAR, INTEGER)", "MAP(['a', 'A'], [1, NULL])", 1)]
    [Arguments("MAP(DECIMAL(9, 2)[], VARCHAR)", "MAP([[1.25, 2], []], ['a', NULL])", 5)]
    [Arguments("MAP(STRUCT(x INTEGER, y DATE), INTEGER)", "MAP([{'x': 1, 'y': DATE '2020-01-02'}, {'x': NULL, 'y': NULL}], [1, 2])", 5)]
    [Arguments("MAP(STRUCT(x INTEGER), INTEGER)", "MAP([], [])", 5)]
    [Arguments("MAP(INTEGER, MAP(MAP(INTEGER, INTEGER), INTEGER))", "MAP([1], [MAP([MAP([2], [3])], [4])])", 5)]
    [Arguments("MAP(UNION(n INTEGER, s VARCHAR), INTEGER)", "MAP([union_value(n := 1)::UNION(n INTEGER, s VARCHAR)], [5])", 5)]
    [Arguments("MAP(point, INTEGER)", "MAP([{'x': 1}], [1])", 5)]
    [Arguments("MAP(BLOB, INTEGER)", "MAP(['ab'::BLOB, ''::BLOB], [1, 2])", 1)]
    [Arguments("MAP(DOUBLE, INTEGER)", "MAP([1.5::DOUBLE, 'NaN'::DOUBLE, '-Infinity'::DOUBLE], [1, 2, 3])", 1)]
    [Arguments("MAP(BOOLEAN, INTEGER)", "MAP([true, false], [1, 2])", 1)]
    [Arguments("MAP(DATE, INTEGER)", "MAP([DATE '2020-01-02'], [1])", 1)]
    [Arguments("MAP(TIMESTAMPTZ, INTEGER)", "MAP([TIMESTAMPTZ '2020-01-02 03:04:05.123456+02'], [1])", 1)]
    [Arguments("MAP(UUID, INTEGER)", "MAP(['6f9619ff-8b86-d011-b42d-00c04fc964ff'::UUID], [1])", 1)]
    [Arguments("MAP(INTERVAL, INTEGER)", "MAP([INTERVAL '1 month 2 days'], [1])", 1)]
    public async Task NestedValuesSurvive(string type, string value, int version)
    {
        using var root = new TransferRoot();
        var definition = type.Contains("point", StringComparison.Ordinal) ? "CREATE TYPE point AS STRUCT(x INTEGER); " : string.Empty;
        await SqlCatalogTestHelpers.SetupAsync(root.Database, $"{definition}CREATE TABLE v (a {type}); INSERT INTO v VALUES ({value}), (NULL)");
        var copy = await CopyAsync(root, Json);
        const string query = "SELECT a, CAST(a AS VARCHAR) AS t FROM v";
        await Assert.That(string.Join('\n', await TransferRoot.RowsAsync(copy.Current, query)))
            .IsEqualTo(string.Join('\n', await TransferRoot.RowsAsync(root.Database.Current, query)));
        await Assert.That(await File.ReadAllTextAsync(root.Combine("out/manifest.json"))).Contains($"\"version\": {version}");
    }

    /// <summary>A spatial index is created again and used by the copy.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SpatialIndexesSurvive()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("LOAD spatial");
        await SqlCatalogTestHelpers.SetupAsync(root.Database, "CREATE TABLE places (id INTEGER, g GEOMETRY); INSERT INTO places VALUES (1, ST_Point(1, 2)), (2, NULL); "
            + "CREATE INDEX near ON places USING RTREE (g)");
        _ = await root.ExecuteAsync("EXPORT DATABASE 'out' (FORMAT json)");
        var copy = root.Create();
        _ = await copy.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        _ = await copy.ExecuteSqlAsync(Import, CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT id FROM places WHERE ST_Within(g, ST_GeomFromText('POLYGON((0 0, 3 0, 3 3, 0 3, 0 0))'))")).IsEqualTo("1");
        _ = await copy.ExecuteSqlAsync("EXPORT DATABASE 'again' (FORMAT json)", CancellationToken.None);
        await Assert.That(await File.ReadAllTextAsync(root.Combine("again/schema.sql"))).IsEqualTo(await File.ReadAllTextAsync(root.Combine("out/schema.sql")));
    }

    /// <summary>A table can have a name that its data file cannot have on every system.</summary>
    /// <param name="table">SQL name.</param>
    /// <param name="format">Data format.</param>
    /// <param name="version">Manifest version of the export.</param>
    /// <param name="file">Data file.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("Manifest", Json, 5, "table-2.json")]
    [Arguments("manifest", Csv, 1, "manifest.csv")]
    [Arguments("AUX", Parquet, 5, "table-1.parquet")]
    [Arguments("com1", Csv, 5, "table-1.csv")]
    [Arguments("com10", Csv, 1, "com10.csv")]
    [Arguments("\"!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!!\"", Json, 5, "table-2.json")]
    public async Task EveryNameHasADataFile(string table, string format, int version, string file)
    {
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, $"CREATE TABLE {table} (id INTEGER); INSERT INTO {table} VALUES (7); CREATE TABLE lines (id INTEGER)");
        var copy = await CopyAsync(root, format);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, $"SELECT id FROM {table}")).IsEqualTo("7");
        await Assert.That(File.Exists(root.Combine($"out/{file}"))).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(root.Combine("out/load.sql"))).Contains($"FROM '{file}'");
        await Assert.That(await File.ReadAllTextAsync(root.Combine("out/manifest.json"))).Contains($"\"version\": {version}");
    }

    /// <summary>An import accepts every record that an export writes, although COPY limits them.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LargeJsonRecordsSurvive()
    {
        const string length = "17000000";
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, $"CREATE TABLE t (a VARCHAR); INSERT INTO t SELECT repeat('x', {length})");
        _ = await root.ExecuteAsync("EXPORT DATABASE 'out' (FORMAT json)");
        var copy = root.Create();
        _ = await copy.ExecuteSqlAsync(Import, CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT length(a) FROM t")).IsEqualTo(length);
        await Assert.That(async () => await copy.ExecuteSqlAsync("COPY t FROM 'out/t.json'", CancellationToken.None)).ThrowsException();
    }

    /// <summary>Temporary objects neither replace the stored ones in an export nor receive the rows of an import.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TemporaryObjectsDoNotReplaceStoredOnes()
    {
        const string hide = "CREATE TEMP TABLE t (other VARCHAR); CREATE TEMP MACRO one() AS 100; CREATE TEMP VIEW v AS SELECT 5 AS a, 6 AS b";
        using var root = new TransferRoot();
        await SqlCatalogTestHelpers.SetupAsync(root.Database, "CREATE TABLE t (id INTEGER); INSERT INTO t VALUES (7); CREATE MACRO one() AS 1; "
            + "CREATE VIEW v AS SELECT id + one() AS id FROM t; CREATE VIEW w AS SELECT id FROM v");
        await SqlCatalogTestHelpers.SetupAsync(root.Database, hide);
        _ = await root.ExecuteAsync("EXPORT DATABASE 'out'");
        await Assert.That(await File.ReadAllTextAsync(root.Combine("out/t.csv"))).Contains("7");
        var copy = root.Create();
        await SqlCatalogTestHelpers.SetupAsync(copy, hide);
        _ = await copy.ExecuteSqlAsync(Import, CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT id FROM main.w")).IsEqualTo("8");
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT count(*) FROM t")).IsEqualTo("0");
    }

    /// <summary>The directory of the file grant can have characters that a statement reads as a pattern.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RootCanLookLikeAPattern()
    {
        using var root = new TransferRoot();
        var directory = Directory.CreateDirectory(root.Combine("data [1] {a}")).FullName;
        var source = new Database { FileTransferRoot = directory };
        await SqlCatalogTestHelpers.SetupAsync(source, "CREATE TABLE t (id INTEGER); INSERT INTO t VALUES (7)");
        _ = await source.ExecuteSqlAsync("EXPORT DATABASE 'out'", CancellationToken.None);
        var copy = new Database { FileTransferRoot = directory };
        _ = await copy.ExecuteSqlAsync(Import, CancellationToken.None);
        _ = await copy.ExecuteSqlAsync("COPY t FROM 'out/t.csv'", CancellationToken.None);
        _ = await copy.ExecuteSqlAsync("COPY t FROM 'out/t*.csv'", CancellationToken.None);
        await Assert.That(await SqlCatalogTestHelpers.ReadAsync(copy.Current, "SELECT sum(id) FROM t")).IsEqualTo("21");
    }

    /// <summary>Exports, imports into another database, and checks that a second export writes the same files.</summary>
    /// <param name="root">Source.</param>
    /// <param name="format">Data format.</param>
    /// <returns>Imported database.</returns>
    private static async Task<Database> CopyAsync(TransferRoot root, string format)
    {
        var rows = await root.ExecuteAsync($"EXPORT DATABASE 'out' (FORMAT {format})");
        var copy = root.Create();
        await Assert.That(await copy.ExecuteSqlAsync(Import, CancellationToken.None)).IsEqualTo(rows);
        _ = await copy.ExecuteSqlAsync($"EXPORT DATABASE 'again' (FORMAT {format})", CancellationToken.None);
        foreach (var file in Directory.GetFiles(root.Combine("out")))
        {
            var again = root.Combine($"again/{Path.GetFileName(file)}");
            await Assert.That(Convert.ToHexString(await File.ReadAllBytesAsync(again))).IsEqualTo(Convert.ToHexString(await File.ReadAllBytesAsync(file)));
        }

        return copy;
    }
}
