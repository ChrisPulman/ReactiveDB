// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises explicit recursive headings in positional insertion sources.</summary>
public sealed class SqlRecursiveOrdinalTests
{
    /// <summary>Target with two independent positions.</summary>
    private const string CreateItems = "CREATE TABLE items (x INT, y INT)";

    /// <summary>Mutual recursion with repeated aliases in both anchors and steps.</summary>
    private const string MutualInsert = "WITH RECURSIVE a(x, y) AS (SELECT 1 AS n, 1 AS n UNION ALL SELECT x + 1 AS n, x + 1 AS n FROM b WHERE x < 3), "
        + "b(x, y) AS (SELECT 1 AS n, 1 AS n UNION ALL SELECT x + 1 AS n, x + 1 AS n FROM a WHERE x < 3) INSERT INTO items SELECT x, y FROM a";

    /// <summary>Preserves every position in anchors and recursive steps with repeated expression names.</summary>
    /// <param name="body">The headed definition and insertion source.</param>
    /// <param name="first">Expected first second-column value.</param>
    /// <param name="last">Expected final second-column value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH RECURSIVE t(x, y) AS (SELECT 1, 2 UNION ALL SELECT x + 1, x + 1 FROM t WHERE x < 3) INSERT INTO items SELECT x, y FROM t", 2, 3)]
    [Arguments("WITH RECURSIVE t(x, y) AS (SELECT 1, 2 UNION SELECT x + 1, x + 1 FROM t WHERE x < 3) INSERT INTO items SELECT x, y FROM t", 2, 3)]
    [Arguments("WITH RECURSIVE t(x, y) AS (SELECT 1 AS n, 2 AS n UNION ALL SELECT x + 1 AS n, y + 2 AS n FROM t WHERE x < 3) INSERT INTO items SELECT x, y FROM t", 2, 6)]
    [Arguments("WITH RECURSIVE t(x, y) AS (SELECT 1 + 0, 1 + 0 UNION ALL SELECT x + 1, x + 1 FROM t WHERE x < 3) INSERT INTO items SELECT x, y FROM t", 1, 3)]
    [Arguments("WITH RECURSIVE seed AS (SELECT 1 AS n), t(x, y) AS (SELECT n, n FROM seed UNION ALL SELECT x + 1, x + 1 FROM t WHERE x < 3) INSERT INTO items SELECT x, y FROM t", 1, 3)]
    [Arguments("INSERT INTO items WITH RECURSIVE t(x, y) AS (SELECT 1, 2 UNION ALL SELECT x + 1, x + 1 FROM t WHERE x < 3) SELECT x, y FROM t", 2, 3)]
    [Arguments("WITH RECURSIVE t(x, y) AS (SELECT 1, 2 UNION ALL SELECT x + 1, x + 1 FROM t WHERE x < 3) INSERT INTO items SELECT * FROM (SELECT x, y FROM t) AS nested", 2, 3)]
    [Arguments(MutualInsert, 1, 3)]
    [Arguments("WITH RECURSIVE t(x, y, z) AS (SELECT 1, 2, 4 UNION ALL SELECT x + 1, x + 1, x + 1 FROM t WHERE x < 3) INSERT INTO items SELECT x, z FROM t", 4, 3)]
    public async Task InsertPreservesHeadedPositions(string body, int first, int last)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        const int count = 3;
        await Assert.That(await db.ExecuteSqlAsync(body, token)).IsEqualTo((long)count);
        var rows = await db.Current.QuerySql("SELECT x, y FROM items ORDER BY x", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0]["y"]).IsEqualTo(first);
        await Assert.That(rows[^1]["x"]).IsEqualTo(count);
        await Assert.That(rows[^1]["y"]).IsEqualTo(last);
    }

    /// <summary>Binds independent parameters in repeated aliases before recursive projection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParameterizedHeadedPositions()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync(CreateItems, CancellationToken.None);
        var command = SqlParameters.Prepare("INSERT INTO items WITH RECURSIVE t(x, y) AS (SELECT $1 AS n, $2 AS n UNION ALL SELECT x + 1 AS n, y + 2 AS n FROM t WHERE x < $3) SELECT x, y FROM t");
        const int count = 3;
        const int second = 7;
        const int final = 11;
        await Assert.That(await command.Bind(1, second, count).ExecuteAsync(db)).IsEqualTo((long)count);
        var rows = await db.Current.QuerySql("SELECT y FROM items ORDER BY x", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["y"]).IsEqualTo(second);
        await Assert.That(rows[^1]["y"]).IsEqualTo(final);
    }

    /// <summary>Rejects incomplete and duplicate explicit headings before publishing rows.</summary>
    /// <param name="heading">The invalid column heading.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x")]
    [Arguments("x, y, z")]
    [Arguments("x, x")]
    public async Task InvalidHeadingsFailAtomically(string heading)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        var sql = $"WITH RECURSIVE t({heading}) AS (SELECT 1, 2 UNION ALL SELECT x + 1, x + 1 FROM t WHERE x < 3) INSERT INTO items SELECT * FROM t";
        var error = await Assert.That(async () => await db.ExecuteSqlAsync(sql, token)).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("Column names");
        var rows = await db.Current.QuerySql("SELECT * FROM items", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Retains standalone duplicate-name validation for ordinary and recursive definitions.</summary>
    /// <param name="sql">The standalone projection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WITH t(x, y) AS (SELECT 1 AS n, 2 AS n) SELECT x, y FROM t")]
    [Arguments("WITH RECURSIVE t(x, y) AS (SELECT 1 AS n, 2 AS n UNION ALL SELECT x + 1, x + 1 FROM t WHERE x < 3) SELECT x, y FROM t")]
    [Arguments("WITH RECURSIVE t(x, y) AS (SELECT 1, 2 UNION ALL SELECT x + 1, x + 1 FROM t WHERE x < 3) SELECT x, y FROM t")]
    public async Task StandaloneHeadingsRetainValidation(string sql)
    {
        var db = new Database();
        var error = await Assert.That(async () => await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Duplicate projection column.");
    }
}
