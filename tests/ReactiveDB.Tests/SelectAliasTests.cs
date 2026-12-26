// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks results, declarations, recovery and diagnostics of select-list aliases without AS.</summary>
public sealed class SelectAliasTests
{
    /// <summary>Marks each optional keyword in a test statement.</summary>
    private const string Mark = "~";

    /// <summary>Query over the stored view.</summary>
    private const string ViewQuery = "SELECT parity p, \"row count\" n FROM grouped ORDER BY p";

    /// <summary>Rows of the stored view.</summary>
    private const string ViewRows = "0|1;1|2";

    /// <summary>Returns the same labels and rows as explicit aliases.</summary>
    /// <param name="marked">Query with a mark for each optional keyword.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT a + b ~total, count(*) ~n FROM t GROUP BY 1 ORDER BY total")]
    [Arguments("SELECT b ~g, sum(a) ~\"the sum\" FROM t GROUP BY g HAVING count(*) > 1 ORDER BY g")]
    [Arguments("SELECT CAST(a AS BIGINT) ~c, a::VARCHAR ~v, 'x' ~s, 1.5 ~d, -a ~m FROM t ORDER BY c")]
    [Arguments("SELECT row_number() OVER (ORDER BY a) ~r, sum(b) OVER w ~s FROM t WINDOW w AS (ORDER BY a) ORDER BY r")]
    [Arguments("SELECT b ~g, sum(sum(a)) OVER () ~s FROM t GROUP BY b ORDER BY g")]
    [Arguments("SELECT CASE WHEN a > 1 THEN 'high' ELSE 'low' END ~k, (SELECT max(a) ~m FROM t) ~best FROM t ORDER BY k")]
    [Arguments("SELECT a IS NULL ~n, a IN (1, 2) ~i, s LIKE 'x%' ~l, s COLLATE nocase ~c FROM t ORDER BY a")]
    [Arguments("SELECT DATE '2024-01-01' ~d, INTERVAL 1 day ~i, INTERVAL '2 days' ~j, count(*) FILTER (WHERE a > 1) ~f FROM t")]
    [Arguments("WITH w AS (SELECT a ~x FROM t) SELECT q.y FROM (SELECT x + 1 ~y FROM w) q ORDER BY y")]
    [Arguments("SELECT a ~x FROM t UNION ALL SELECT b ~y FROM t ORDER BY x")]
    [Arguments("WITH RECURSIVE r AS (SELECT 1 ~n UNION ALL SELECT n + 1 ~m FROM r WHERE n < 3) SELECT n ~q FROM r ORDER BY q")]
    [Arguments("DESCRIBE SELECT a ~x, count(*) ~n FROM t GROUP BY a")]
    public async Task MatchesExplicitAlias(string marked)
    {
        var database = await FixtureAsync();
        var actual = await ReadAsync(database, marked.Replace(Mark, string.Empty, StringComparison.Ordinal));
        await Assert.That(actual).IsEqualTo(await ReadAsync(database, marked.Replace(Mark, "AS ", StringComparison.Ordinal)));
        await Assert.That(actual).IsNotEmpty();
    }

    /// <summary>Unlabelled postfix syntax keeps the output name of its full text.</summary>
    /// <param name="expression">Expression that ends with a word.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INTERVAL 1 day")]
    [Arguments("s COLLATE nocase")]
    [Arguments("DATE '2024-01-01'")]
    [Arguments("a IS NOT NULL")]
    public async Task KeepsUnlabelledName(string expression)
    {
        var database = await FixtureAsync();
        var rows = await database.Current.QuerySql($"SELECT {expression} FROM t LIMIT 1", CancellationToken.None).ToArrayAsync();
        await Assert.That(string.Join(',', rows[0].Keys)).IsEqualTo(expression);
    }

    /// <summary>Labels copied, created and returned columns, and columns of macros and prepared queries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesAndDefinitionsUseAlias()
    {
        var token = CancellationToken.None;
        var database = await FixtureAsync();
        _ = await database.ExecuteSqlAsync("CREATE TABLE copied AS SELECT a k, b * 2 twice FROM t", token);
        await Assert.That(await ReadAsync(database, "SELECT k, twice FROM copied WHERE k = 1")).IsEqualTo("k,twice:1|20");
        var inserted = await database.ExecuteReturningAsync("INSERT INTO copied SELECT 9 k, 8 other RETURNING k id, twice + 1 \"next value\"", token);
        await Assert.That(string.Join(',', inserted[0].Keys)).IsEqualTo("id,next value");
        await Assert.That(SqlCriterionRows.Format(inserted)).IsEqualTo("9|9");
        var updated = await database.ExecuteReturningAsync("UPDATE copied SET twice = 1 WHERE k = 9 RETURNING twice t", token);
        await Assert.That(updated[0]["t"]).IsEqualTo(1);
        _ = await database.ExecuteSqlAsync("CREATE MACRO above(low) AS TABLE SELECT a found FROM t WHERE a > low", token);
        await Assert.That(await ReadAsync(database, "SELECT found f FROM above(2)")).IsEqualTo("f:3");
        _ = await database.ExecuteSqlAsync("PREPARE pick AS SELECT a chosen FROM t WHERE a = ?", token);
        await Assert.That(await ReadAsync(database, "EXECUTE pick(2)")).IsEqualTo("chosen:2");
    }

    /// <summary>Binds aliases in scripts, connections, transactions, file calls and Parquet streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EveryEntryPointAcceptsAlias()
    {
        var token = CancellationToken.None;
        using var root = new TransferRoot();
        await using var connection = new DatabaseConnection(root.Database);
        var results = await connection.ExecuteScriptAsync("CREATE TABLE s AS SELECT 1 one; SELECT one uno FROM s; SELECT 2 dos", token);
        await Assert.That(results[0].Rows[0].ContainsKey("uno")).IsTrue();
        await Assert.That(SqlCriterionRows.Format(results[0].Rows)).IsEqualTo("1");
        await Assert.That(results[1].Rows[0].ContainsKey("dos")).IsTrue();
        _ = await root.Database.ExecuteSqlAsync("COPY (SELECT one eins FROM s) TO 'one.parquet' (FORMAT parquet)", token);
        var rows = await root.Database.QueryFilesSqlAsync("SELECT eins n, count(*) c FROM read_parquet('one.parquet') GROUP BY 1", token).ToArrayAsync();
        await Assert.That(SqlCriterionRows.Format(rows)).IsEqualTo("1|1");
        await Assert.That(string.Join(',', rows[0].Keys)).IsEqualTo("n,c");
        await using var stream = new MemoryStream(await File.ReadAllBytesAsync(root.Combine("one.parquet"), token));
        var schema = await Parquet.QuerySchemaAsync(stream, "SELECT name label FROM parquet_schema('input') WHERE name = 'eins'", token).ToArrayAsync();
        await Assert.That(schema[0]["label"]).IsEqualTo("eins");
    }

    /// <summary>Stored definitions keep their labels after journal replay and after a checkpoint.</summary>
    /// <param name="checkpoint">Whether to checkpoint before reopening.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DefinitionsSurviveReopen(bool checkpoint)
    {
        var token = CancellationToken.None;
        using var root = new TransferRoot();
        var path = root.Combine("alias.dbrx");
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await database.ExecuteSqlAsync("CREATE TABLE source AS SELECT i::INTEGER id FROM range(1, 4) r(i)", token);
            _ = await database.ExecuteSqlAsync("CREATE VIEW grouped AS SELECT id % 2 parity, count(*) \"row count\" FROM source GROUP BY parity", token);
            _ = await database.ExecuteSqlAsync("CREATE MACRO doubled() AS TABLE SELECT id * 2 twice FROM source", token);
            await Assert.That(async () => await database.ExecuteSqlAsync("CREATE VIEW broken AS SELECT id a b FROM source", token)).Throws<FormatException>();
            if (checkpoint)
            {
                await database.CheckpointAsync(token);
            }
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await SqlCriterionRows.ReadAsync(restored.Current, ViewQuery)).IsEqualTo(ViewRows);
        await Assert.That(await SqlCriterionRows.ReadAsync(restored.Current, "SELECT max(twice) m FROM doubled()")).IsEqualTo("6");
        await Assert.That(async () => await SqlCriterionRows.ReadAsync(restored.Current, "SELECT * FROM broken")).Throws<KeyNotFoundException>();
    }

    /// <summary>Queries report offsets in the original text, not in the text with inserted keywords.</summary>
    /// <param name="prefix">Text before the unexpected token.</param>
    /// <param name="token">Unexpected token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 1 a, 2 b, ", "@")]
    [Arguments("SELECT 1 a, 2 b,\r\n 3 + ", ")")]
    [Arguments("SELECT 1 a, 2 FORM ", "t")]
    public async Task QueryErrorsUseOriginalOffsets(string prefix, string token)
    {
        var error = await Assert.That(async () => await SqlCriterionRows.ReadAsync(new Database().Current, prefix + token)).Throws<FormatException>();
        await CheckLocationAsync(error!, prefix, token);
    }

    /// <summary>Writes report original offsets through each public boundary.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WriteErrorsUseOriginalOffsets()
    {
        const string prefix = "INSERT INTO t SELECT 1 a, 2 b, 3 + ";
        const string unexpected = ")";
        const string sql = prefix + unexpected;
        var token = CancellationToken.None;
        var database = await FixtureAsync();
        await using var connection = new DatabaseConnection(database);
        using var root = new TransferRoot();
        await using var file = await DatabaseFile.OpenAsync(root.Combine("errors.dbrx"), new(), token);
        _ = await file.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b INTEGER, s VARCHAR)", token);
        Func<Task>[] writes =
        [
            async () => await database.ExecuteSqlAsync(sql, token),
            async () => await database.ExecuteReturningAsync(sql, token),
            async () => await connection.ExecuteSqlAsync(sql, token),
            async () => await connection.ExecuteReturningAsync(sql, token),
            async () => await file.ExecuteSqlAsync(sql, token),
            async () => await file.ExecuteReturningAsync(sql, token),
        ];
        foreach (var write in writes)
        {
            var error = await Assert.That(write).Throws<FormatException>();
            await CheckLocationAsync(error!, prefix, unexpected);
        }
    }

    /// <summary>Duplicate labels and unknown columns still fail.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidAliasesFail()
    {
        var database = await FixtureAsync();
        await Assert.That(async () => await ReadAsync(database, "SELECT a x, b x FROM t")).Throws<FormatException>();
        await Assert.That(async () => await ReadAsync(database, "SELECT missing x FROM t")).Throws<ArgumentException>();
        await Assert.That(async () => await ReadAsync(database, "SELECT a x, x y FROM t")).Throws<ArgumentException>();
    }

    /// <summary>Table aliases without AS already work for each kind of source.</summary>
    /// <param name="sql">Query or write with an implicit table alias.</param>
    /// <param name="expected">Labels and rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT x.a FROM t x WHERE x.a = 1", "a:1")]
    [Arguments("SELECT x.a, y.b FROM t x JOIN t y ON x.a = y.a WHERE x.a = 1", "a,b:1|10")]
    [Arguments("SELECT x.a FROM (SELECT a FROM t) x WHERE x.a = 1", "a:1")]
    [Arguments("WITH w AS (SELECT a FROM t) SELECT x.a FROM w x WHERE x.a = 1", "a:1")]
    [Arguments("SELECT x.i FROM range(1) x(i)", "i:0")]
    [Arguments("SELECT x.p FROM (VALUES (4)) x(p)", "p:4")]
    public async Task TableAliasesWithoutKeyword(string sql, string expected) =>
        await Assert.That(await ReadAsync(await FixtureAsync(), sql)).IsEqualTo(expected);

    /// <summary>Checks the source span and line of a syntax error.</summary>
    /// <param name="error">Failure.</param>
    /// <param name="prefix">Text before the token.</param>
    /// <param name="token">Unexpected token.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckLocationAsync(Exception error, string prefix, string token)
    {
        var diagnostic = SqlDiagnostic.Get(error)!;
        await Assert.That(diagnostic.Code).IsEqualTo("SQL_SYNTAX");
        await Assert.That(diagnostic.Start).IsEqualTo(prefix.Length);
        await Assert.That(diagnostic.Length).IsEqualTo(token.Length);
        await Assert.That(diagnostic.Line).IsEqualTo(prefix.Split('\n').Length);
    }

    /// <summary>Creates three rows.</summary>
    /// <returns>Database with a table named t.</returns>
    private static async Task<Database> FixtureAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER PRIMARY KEY, b INTEGER, s VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1, 10, 'x'), (2, 20, 'y'), (3, 10, 'z')", CancellationToken.None);
        return database;
    }

    /// <summary>Reads labels and rows.</summary>
    /// <param name="database">Database.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Labels, a colon and the formatted rows.</returns>
    private static async Task<string> ReadAsync(Database database, string sql)
    {
        var rows = await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        return $"{string.Join(',', rows[0].Keys)}:{SqlCriterionRows.Format(rows)}";
    }
}
