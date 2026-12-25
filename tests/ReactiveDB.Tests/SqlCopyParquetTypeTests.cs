// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies that Parquet COPY and EXPORT keep declared SQL types and replace files atomically.</summary>
public sealed class SqlCopyParquetTypeTests
{
    /// <summary>Rows written by the round-trip tests.</summary>
    private const long Rows = 3;

    /// <summary>Rows spanning several row groups.</summary>
    private const long Streamed = 2500;

    /// <summary>Output file.</summary>
    private const string Output = "out.parquet";

    /// <summary>Replacement of the output file from the source table.</summary>
    private const string Replace = "COPY src TO 'out.parquet' (OVERWRITE true)";

    /// <summary>Copy of the source table to the output file.</summary>
    private const string Export = "COPY src TO 'out.parquet'";

    /// <summary>Load of the output file into the destination table.</summary>
    private const string Import = "COPY dst FROM 'out.parquet'";

    /// <summary>Lowest buffer limit, which rejects any buffered input above one row.</summary>
    private const string Limit = "SET buffer_max_rows TO 1";

    /// <summary>One column of every scalar type that has a Parquet representation.</summary>
    private const string Scalars =
        "a BOOLEAN, b TINYINT, c SMALLINT, d INTEGER, e BIGINT, f UTINYINT, g USMALLINT, h UINTEGER, i UBIGINT, j REAL, k DOUBLE, l VARCHAR(10), "
        + "m BLOB, n UUID, o DATE, p TIME, q TIMESTAMP, r TIMESTAMP_S, s TIMESTAMP_MS, t TIMESTAMP_NS, u TIMESTAMP WITH TIME ZONE, v DECIMAL(38,18), w NUMERIC(4,2), x DECIMAL, y JSON";

    /// <summary>Stored declarations of the scalar columns. Seconds use milliseconds and JSON is text.</summary>
    private const string ScalarTypes =
        "BOOLEAN|TINYINT|SMALLINT|INTEGER|BIGINT|UTINYINT|USMALLINT|UINTEGER|UBIGINT|FLOAT|DOUBLE|VARCHAR|"
        + "BLOB|UUID|DATE|TIME|TIMESTAMP|TIMESTAMP_MS|TIMESTAMP_MS|TIMESTAMP_NS|TIMESTAMP WITH TIME ZONE|DECIMAL(38,18)|DECIMAL(4,2)|DECIMAL(18,3)|VARCHAR";

    /// <summary>Lists, structs and maps, including binary, decimal and temporal leaves.</summary>
    private const string Nested =
        "id INTEGER, l BIGINT[], ll INTEGER[][], fixed INTEGER[2], s STRUCT(big BIGINT, money DECIMAL(38,18), at TIMESTAMP_NS, raw BLOB), m MAP(VARCHAR, DECIMAL(20,2)), "
        + "deep STRUCT(items STRUCT(n BIGINT)[], lookup MAP(INTEGER, BLOB[]))";

    /// <summary>Empty and all-null columns keep every declared scalar type.</summary>
    /// <param name="insert">Optional all-null row.</param>
    /// <param name="count">Expected rows.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("", 0L)]
    [Arguments("INSERT INTO src (d) VALUES (NULL)", 1L)]
    public async Task KeepsDeclaredTypesWithoutValues(string insert, long count)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE src ({Scalars})");
        if (insert.Length != 0)
        {
            _ = await root.ExecuteAsync(insert);
        }

        await Assert.That(await root.ExecuteAsync(Export)).IsEqualTo(count);
        await Assert.That(await TypesAsync(root)).IsEqualTo(ScalarTypes);
        _ = await root.ExecuteAsync($"CREATE TABLE dst ({Scalars})");
        await Assert.That(await root.ExecuteAsync(Import)).IsEqualTo(count);
        await SameAsync(root, "SELECT * FROM src", "SELECT * FROM dst");
    }

    /// <summary>Empty nested columns keep their element, field, key and value types.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task KeepsNestedTypesWithoutValues()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE src ({Nested})");
        await Assert.That(await root.ExecuteAsync(Export)).IsEqualTo(0L);
        await Assert.That(await TypesAsync(root)).IsEqualTo(
            "INTEGER|BIGINT[]|INTEGER[][]|INTEGER[]|STRUCT(big BIGINT, money DECIMAL(38,18), at TIMESTAMP_NS, raw BLOB)|"
            + "MAP(VARCHAR, DECIMAL(20,2))|STRUCT(items STRUCT(n BIGINT)[], lookup MAP(INTEGER, BLOB[]))");
    }

    /// <summary>Decimal, time and timestamp values survive a round trip exactly.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RoundTripsDecimalAndTemporalValues()
    {
        using var root = new TransferRoot();
        const string columns = "id INTEGER, v DECIMAL(38,18), w DECIMAL(4,2), p TIME, q TIMESTAMP, r TIMESTAMP_S, s TIMESTAMP_MS, t TIMESTAMP_NS, u TIMESTAMPTZ";
        _ = await root.ExecuteAsync($"CREATE TABLE src ({columns})");
        _ = await root.ExecuteAsync(
            """
            INSERT INTO src VALUES
            (1, '12345678901234567890.123456789012345678', 99.99, '23:59:59.123456', '2024-01-02 03:04:05.123456', '2024-01-02 03:04:05', '2024-01-02 03:04:05.123',
                '2024-01-02 03:04:05.123456789', '2024-01-02 03:04:05.123456+02:00'),
            (2, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
            (3, '-99999999999999999999.999999999999999999', -0.01, '00:00:00', '0001-01-01 00:00:00', '1969-12-31 23:59:59', '1969-12-31 23:59:59.999',
                '1969-12-31 23:59:59.999999999', '1969-12-31 23:59:59.999999+00:00')
            """);
        await RoundTripAsync(root, columns);
    }

    /// <summary>Lists, structs and maps survive a round trip with nulls and empty collections.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RoundTripsNestedValues()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE src ({Nested})");
        _ = await root.ExecuteAsync(
            """
            INSERT INTO src VALUES
            (1, [9007199254740993, NULL], [[1], [], NULL], [1, 2],
                {'big': 5, 'money': '1.000000000000000001', 'at': '2024-01-02 03:04:05.123456789', 'raw': '\x00\xff'},
                MAP(['a', 'b'], [1.25, NULL]), {'items': [{'n': 1}, {'n': NULL}], 'lookup': MAP([7], [['\x01']])}),
            (2, NULL, NULL, NULL, NULL, NULL, NULL),
            (3, [], [], [3, NULL], {'big': NULL, 'money': NULL, 'at': NULL, 'raw': NULL}, MAP([], []), {'items': [], 'lookup': NULL})
            """);
        await RoundTripAsync(root, Nested);
    }

    /// <summary>EXPORT DATABASE writes declared types for an empty and a filled table, and IMPORT restores them.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExportsDeclaredTypes()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE blank (big BIGINT, money DECIMAL(38,18), at TIMESTAMP, tags VARCHAR[])");
        _ = await root.ExecuteAsync("CREATE TABLE filled (big BIGINT, money DECIMAL(38,18), at TIMESTAMP, tags VARCHAR[])");
        _ = await root.ExecuteAsync("INSERT INTO filled VALUES (NULL, 1.5, '2024-01-02 03:04:05', ['x', NULL])");
        await Assert.That(await root.ExecuteAsync("EXPORT DATABASE 'out' (FORMAT parquet)")).IsEqualTo(1L);
        const string expected = "BIGINT|DECIMAL(38,18)|TIMESTAMP|VARCHAR[]";
        await Assert.That(await TypesAsync(root, "out/blank.parquet")).IsEqualTo(expected);
        await Assert.That(await TypesAsync(root, "out/filled.parquet")).IsEqualTo(expected);

        var copy = root.Create();
        await Assert.That(await copy.ExecuteSqlAsync("IMPORT DATABASE 'out'", CancellationToken.None)).IsEqualTo(1L);
        const string query = "SELECT big, CAST(money AS VARCHAR) AS money, at, to_json(tags) AS tags FROM filled";
        await Assert.That(await TransferRoot.RowsAsync(copy.Current, query)).IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, query));
    }

    /// <summary>Expressions without a declaration use the common type of every value rather than the first.</summary>
    /// <param name="query">Source query.</param>
    /// <param name="type">Expected stored type.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("SELECT i + 1 AS v, i * 2 AS w FROM range(2) r(i)", "BIGINT|BIGINT")]
    [Arguments("SELECT 1 AS v UNION ALL SELECT 2.5", "DECIMAL(28,1)")]
    [Arguments("SELECT NULL AS v", "INTEGER")]
    [Arguments("SELECT 1.5::DECIMAL(4,2) AS v", "DECIMAL(4,2)")]
    [Arguments("SELECT [1, 2] AS v", "INTEGER[]")]
    public async Task InfersUndeclaredTypes(string query, string type)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"COPY ({query}) TO '{Output}'");
        await Assert.That(await TypesAsync(root)).IsEqualTo(type);
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, $"SELECT count(*) AS n FROM ({query}) q"))
            .IsEquivalentTo([$"n=Int64:{(await ReadAsync(root)).Count};"]);
    }

    /// <summary>Declared columns stream through a buffer limit below the row count.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StreamsDeclaredColumns()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id BIGINT, money DECIMAL(38,18))");
        _ = await root.ExecuteAsync("INSERT INTO src SELECT i AS id, i AS money FROM range(2500) r(i)");
        _ = await root.ExecuteAsync(Limit);
        await Assert.That(await root.ExecuteAsync(Export)).IsEqualTo(Streamed);
        var rows = await ReadAsync(root);
        await Assert.That(rows.Count).IsEqualTo((int)Streamed);
        await Assert.That(rows[^1]["id"]).IsEqualTo(Streamed - 1);
    }

    /// <summary>Types without a Parquet representation fail for empty, null and present values.</summary>
    /// <param name="type">Declared type.</param>
    /// <param name="value">Optional inserted value.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("HUGEINT", "")]
    [Arguments("HUGEINT", "NULL")]
    [Arguments("HUGEINT", "1")]
    [Arguments("INTERVAL", "")]
    [Arguments("HUGEINT[]", "")]
    [Arguments("STRUCT(a INTEGER, b INTERVAL)", "")]
    [Arguments("MAP(HUGEINT, INTEGER)", "")]
    [Arguments("MAP(INTEGER, HUGEINT)", "")]
    [Arguments("TUPLE(INTEGER, VARCHAR)", "ROW(1, 'a')")]
    public async Task RejectsUnsupportedDeclarations(string type, string value)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE src (v {type})");
        if (value.Length != 0)
        {
            _ = await root.ExecuteAsync($"INSERT INTO src VALUES ({value})");
        }

        var error = await Assert.That(async () => await root.ExecuteAsync(Export)).Throws<NotSupportedException>();
        await Assert.That(error!.Message).Contains("'v'");
        await Assert.That(async () => await root.ExecuteAsync("EXPORT DATABASE 'x' (FORMAT parquet)")).Throws<NotSupportedException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>Undeclared values without a storable type name the column and publish nothing.</summary>
    /// <param name="value">Selected expression.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("ROW(1, 2)")]
    [Arguments("{'a-b': 1}")]
    public async Task RejectsUnsupportedExpressions(string value)
    {
        using var root = new TransferRoot();
        var error = await Assert.That(async () => await root.ExecuteAsync($"COPY (SELECT {value} AS v) TO '{Output}'")).Throws<NotSupportedException>();
        await Assert.That(error!.Message).Contains("'v'");
        await Assert.That(error.InnerException).IsTypeOf<FormatException>();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
    }

    /// <summary>A value that fails after complete row groups were staged leaves the old file and no staged file.</summary>
    /// <param name="type">Column type.</param>
    /// <param name="valid">Storable value.</param>
    /// <param name="invalid">Value without a Parquet representation.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("TIMESTAMP", "2024-01-02 03:04:05", "infinity")]
    [Arguments("DATE", "2024-01-02", "10000-01-01")]
    [Arguments("TIME", "01:02:03", "24:00:00")]
    public async Task FailureKeepsTheOldFile(string type, string valid, string invalid)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync($"CREATE TABLE src (id BIGINT, v {type})");
        _ = await root.ExecuteAsync($"INSERT INTO src SELECT i, '{valid}' FROM range(2500) r(i)");
        await Assert.That(await root.ExecuteAsync(Export)).IsEqualTo(Streamed);
        var before = await File.ReadAllBytesAsync(root.Combine(Output));
        _ = await root.ExecuteAsync($"INSERT INTO src VALUES (2500, '{invalid}')");
        await Assert.That(async () => await root.ExecuteAsync(Replace)).Throws<NotSupportedException>();
        await Assert.That((await File.ReadAllBytesAsync(root.Combine(Output))).AsSpan().SequenceEqual(before)).IsTrue();
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEquivalentTo([root.Combine(Output)]);
    }

    /// <summary>Rows can be read with a second token and released after the first row.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReleasesRowsAfterAnEarlyStop()
    {
        var row = new Dictionary<string, object?> { ["v"] = 1 };
        IReadOnlyDictionary<string, object?>[] source = [row, row];
        SqlResult result = new(["v"], source.ToAsyncEnumerable());
        using var binding = new CancellationTokenSource();
        using var reading = new CancellationTokenSource();
        var (_, rows) = await SqlCopyParquet.BindAsync(result, binding.Token);
        await using var cursor = rows.GetAsyncEnumerator(reading.Token);
        await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        await Assert.That(cursor.Current["v"]).IsEqualTo(1);
    }

    /// <summary>Exports the source, checks the result and compares the imported rows.</summary>
    /// <param name="root">Transfer root.</param>
    /// <param name="columns">Column declarations.</param>
    /// <returns>Verification completion.</returns>
    private static async Task RoundTripAsync(TransferRoot root, string columns)
    {
        await Assert.That(await root.ExecuteAsync(Export)).IsEqualTo(Rows);
        _ = await root.ExecuteAsync($"CREATE TABLE dst ({columns})");
        await Assert.That(await root.ExecuteAsync(Import)).IsEqualTo(Rows);
        await SameAsync(root, "SELECT * FROM src ORDER BY id", "SELECT * FROM dst ORDER BY id");
    }

    /// <summary>Compares typed values, including nested content.</summary>
    /// <param name="root">Transfer root.</param>
    /// <param name="expected">Expected query.</param>
    /// <param name="actual">Actual query.</param>
    /// <returns>Verification completion.</returns>
    private static async Task SameAsync(TransferRoot root, string expected, string actual)
    {
        var left = await root.Database.Current.QuerySql(expected, CancellationToken.None).ToArrayAsync();
        var right = await root.Database.Current.QuerySql(actual, CancellationToken.None).ToArrayAsync();
        await Assert.That(right.Length).IsEqualTo(left.Length);
        for (var index = 0; index < left.Length; index++)
        {
            foreach (var (name, value) in left[index])
            {
                await Assert.That(SqlJoinKeys.Equal(value, right[index][name])).IsTrue().Because(name);
                await Assert.That(right[index][name]?.GetType()).IsEqualTo(value?.GetType());
            }
        }
    }

    /// <summary>Reads the SQL declarations stored in a file.</summary>
    /// <param name="root">Transfer root.</param>
    /// <param name="name">File name.</param>
    /// <returns>Declarations in column order, separated by bars.</returns>
    private static async Task<string> TypesAsync(TransferRoot root, string name = Output)
    {
        await using var stream = File.OpenRead(root.Combine(name));
        return string.Join('|', (await SqlFileParquet.ReadAsync(stream, CancellationToken.None)).Types);
    }

    /// <summary>Reads the output file.</summary>
    /// <param name="root">Transfer root.</param>
    /// <returns>Decoded rows.</returns>
    private static async Task<List<IReadOnlyDictionary<string, object?>>> ReadAsync(TransferRoot root)
    {
        await using var stream = File.OpenRead(root.Combine(Output));
        return await Parquet.ReadAsync(stream, CancellationToken.None).ToListAsync();
    }
}
