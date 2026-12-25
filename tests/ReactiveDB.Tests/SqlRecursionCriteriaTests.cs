// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Runs the recursive acceptance criteria that need exact history, collation or cancellation evidence.</summary>
public sealed class SqlRecursionCriteriaTests
{
    /// <summary>Delay that lets an endless recursion start before it is cancelled.</summary>
    private const int CancellationDelay = 50;

    /// <summary>Checks complete rows, including order where the query defines it.</summary>
    /// <param name="id">Criterion.</param>
    /// <param name="sql">Recursive query.</param>
    /// <param name="expected">Rows in ordinal order.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT-10", "WITH RECURSIVE r(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM r WHERE n<4) SELECT n FROM r ORDER BY n", "1;2;3;4")]
    [Arguments("SELECT-10", "WITH RECURSIVE r(n) AS (SELECT 1 UNION SELECT n FROM r) SELECT n FROM r", "1")]
    [Arguments("SELECT-11", "WITH RECURSIVE r(k,v) USING KEY (k) AS (SELECT 1,1 UNION ALL SELECT k,v+1 FROM r WHERE v<3) SELECT k,v FROM r", "1|3")]
    [Arguments(
        "SELECT-12",
        "WITH RECURSIVE r(k,seen) USING KEY (k) AS (SELECT 1,0 UNION ALL SELECT r.k+1, count(h.k) FROM r JOIN recurring.r h ON h.k <= r.k WHERE r.k<4 GROUP BY r.k) SELECT k,seen FROM r",
        "1|0;2|1;3|2;4|3")]
    [Arguments("SELECT-12", "WITH RECURSIVE r(k,v) USING KEY (k) AS (SELECT 1,0 UNION ALL SELECT r.k+1, c.x FROM r CROSS JOIN (VALUES (10),(20)) c(x) WHERE r.k<2) SELECT k,v FROM r", "1|0;2|20")]
    [Arguments("SELECT-12", "WITH RECURSIVE r(a,b,v) USING KEY (a,b) AS (SELECT * FROM (VALUES (1,NULL,1)) s(a,b,v) UNION ALL SELECT a,b,v+1 FROM r WHERE v<3) SELECT a,b,v FROM r", "1|NULL|3")]
    [Arguments("SELECT-12", "WITH RECURSIVE r(k,v) USING KEY (k) AS (SELECT 1 AS k, 1 AS v WHERE FALSE UNION ALL SELECT k,v+1 FROM r) SELECT k,v FROM r", "")]
    [Arguments("SELECT-13", "WITH RECURSIVE r(s) AS (SELECT 'a' COLLATE NOCASE UNION SELECT 'A' FROM r WHERE s COLLATE binary = 'a') SELECT s FROM r", "a")]
    [Arguments("SELECT-13", "WITH RECURSIVE r(s) AS (SELECT 'a' COLLATE NOCASE UNION ALL SELECT 'A' FROM r WHERE s COLLATE binary = 'a') SELECT s FROM r", "A;a")]
    [Arguments("SELECT-13", "WITH RECURSIVE r(s) AS (SELECT 'a' UNION SELECT 'A' COLLATE NOCASE FROM r WHERE s COLLATE binary = 'a') SELECT s FROM r", "a")]
    [Arguments("SELECT-13", "WITH RECURSIVE r(s) AS (SELECT 'a' UNION ALL SELECT 'A' COLLATE NOCASE FROM r WHERE s COLLATE binary = 'a') SELECT s FROM r", "A;a")]
    [Arguments("SELECT-13", "WITH RECURSIVE r(s) AS (SELECT 'a' COLLATE NOCASE WHERE FALSE UNION SELECT 'A' FROM r) SELECT s FROM r", "")]
    [Arguments(
        "SELECT-13",
        "WITH RECURSIVE r(s,t,n) AS (SELECT 'a' COLLATE NOCASE, 'b', 1 UNION ALL SELECT s, t, n+1 FROM r WHERE n<2) SELECT s = 'A' AS x, t = 'B' AS y FROM r",
        "True|False;True|False")]
    [Arguments(
        "SELECT-14",
        "WITH RECURSIVE r(a,b,v) USING KEY (b,a) AS (SELECT a, b COLLATE NOCASE, v FROM (VALUES ('x','a',1),('x','A',2),('X','a',3)) s(a,b,v) UNION SELECT a,b,v FROM r) SELECT a,b,v FROM r",
        "X|a|3;x|A|2")]
    [Arguments(
        "SELECT-14",
        "WITH RECURSIVE r(a,b,v) USING KEY (b,a) AS (SELECT 'x','a' COLLATE NOCASE,1 UNION ALL SELECT r.a,r.b,r.v+1 FROM r JOIN recurring.r h ON h.a = r.a "
            + "AND h.b = r.b WHERE r.b = 'A' AND h.b = 'A' AND r.v<3) SELECT a,b,v FROM r",
        "x|a|3")]
    [Arguments(
        "SELECT-14",
        "WITH RECURSIVE r(a,b,v) USING KEY (b,a) AS (SELECT 'x','a' COLLATE NOCASE,1 UNION ALL SELECT r.a,r.b,r.v+1 FROM r JOIN recurring.r h ON h.a = r.a "
            + "AND h.b = r.b WHERE r.a = 'X' AND r.v<3) SELECT a,b,v FROM r",
        "x|a|1")]
    [Arguments(
        "SELECT-14",
        "WITH RECURSIVE r(a,b,v) USING KEY (b,a) AS (SELECT 'x','a' COLLATE NOCASE,1 UNION ALL SELECT r.a,r.b,r.v+1 FROM r JOIN recurring.r h ON h.a = r.a "
            + "AND h.b = r.b WHERE h.a = 'X' AND r.v<3) SELECT a,b,v FROM r",
        "x|a|1")]
    [Arguments("SELECT-14", "WITH RECURSIVE r(b,v) USING KEY (b) AS (SELECT 'a' COLLATE NOCASE,1 UNION SELECT 'A',v FROM r) SELECT b,v FROM r", "a|1")]
    public async Task ReturnsExpectedRows(string id, string sql, string expected)
    {
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That((id, SqlCriterionRows.FormatUnordered(rows))).IsEqualTo((id, expected));
    }

    /// <summary>SELECT-13 reports conflicting policies while binding, before a source can be enumerated.</summary>
    /// <param name="sql">Recursive query with incompatible policies.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("WITH RECURSIVE r(s) AS (SELECT 'a' COLLATE NOCASE UNION SELECT 'A' COLLATE noaccent FROM r) SELECT s FROM r")]
    [Arguments("WITH RECURSIVE r(s) AS (SELECT 'a' COLLATE NOCASE WHERE FALSE UNION SELECT 'A' FROM r) SELECT s FROM r WHERE s = 'x' COLLATE noaccent")]
    public async Task ConflictingPoliciesFailBeforeEnumeration(string sql)
    {
        var snapshot = new Database().Current;
        var thrown = await Assert.That(() => snapshot.QuerySql(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(thrown!.Message).Contains("collations");
    }

    /// <summary>SELECT-12 fails when a recursive candidate cannot be converted.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RecursivePayloadConversionFails()
    {
        const string sql = "WITH RECURSIVE r(k,v) USING KEY (k) AS (SELECT 1,1 UNION ALL "
            + "SELECT k, CAST(CASE WHEN v=2 THEN 'bad' ELSE '2' END AS INTEGER) FROM r WHERE v<3) SELECT k,v FROM r";
        await Assert.That(static async () => await SqlCriterionRows.ReadAsync(new Database().Current, sql)).Throws<FormatException>();
    }

    /// <summary>Recursion without a stopping predicate runs until its caller cancels it.</summary>
    /// <param name="id">Criterion.</param>
    /// <param name="sql">Endless recursive query.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT-10", "WITH RECURSIVE r(n) AS (SELECT 1 UNION ALL SELECT n FROM r) SELECT count(*) FROM r")]
    [Arguments("SELECT-12", "WITH RECURSIVE r(k,v) USING KEY (k) AS (SELECT 1,1 UNION ALL SELECT k,v FROM r) SELECT k,v FROM r")]
    [Arguments("SELECT-14", "WITH RECURSIVE r(b,v) USING KEY (b) AS (SELECT 'a' COLLATE NOCASE,1 UNION ALL SELECT 'A',v FROM r) SELECT b,v FROM r")]
    public async Task EndlessRecursionStopsOnCancellation(string id, string sql)
    {
        var snapshot = new Database().Current;
        using var cancellation = new CancellationTokenSource(CancellationDelay);
        await Assert.That(async () => await snapshot.QuerySql(sql, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That((id, await SqlCriterionRows.ReadAsync(snapshot, "SELECT 1"))).IsEqualTo((id, "1"));
    }

    /// <summary>SELECT-15 charges every candidate before keyed aggregation folds it.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RowLimitCountsCandidatesBeforeFolding()
    {
        const string sql = "WITH RECURSIVE r(id,v) USING KEY (id, SUM(v)) AS (SELECT * FROM (VALUES (1,1),(1,2),(1,3),(1,4)) s(id,v) "
            + "UNION ALL SELECT id,v FROM r WHERE FALSE) SELECT id,v FROM r";
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 3", CancellationToken.None);
        var thrown = await Assert.That(async () => await SqlCriterionRows.ReadAsync(database.Current, sql)).Throws<InvalidOperationException>();
        await Assert.That(thrown!.Message).Contains("recursive_max_rows");
        _ = await database.ExecuteSqlAsync("SET recursive_max_rows = 4", CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, sql)).IsEqualTo("1|10");
    }
}
