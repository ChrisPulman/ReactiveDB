// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Runs the literal query vectors from the SQL acceptance criteria.</summary>
public sealed class SqlQueryCriteriaTests
{
    /// <summary>Checks complete rows, including order, multiplicity and nulls.</summary>
    /// <param name="id">Criterion.</param>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Rows separated by semicolons and cells by vertical bars.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SQLFRONT-01", "SELECT/* a /* b */ c */1 AS x -- tail", "1")]
    [Arguments("SQLFRONT-02", "SELECT '--/*;*/' AS x", "--/*;*/")]
    [Arguments("SQLFRONT-03", "SELECT 'it''s' AS x, E'a\\nb' AS y, $$c;d$$ AS z", "it's|a\nb|c;d")]
    [Arguments("SQLFRONT-04", "SELECT 'a'\n'b' AS x", "ab")]
    [Arguments("SQLFRONT-07", "SELECT 1 + 2 * 3 AS x, (1 + 2) * 3 AS y", "7|9")]
    [Arguments("SQLFRONT-07", "SELECT NOT 1 = 1 OR TRUE AS x", "True")]
    [Arguments("SQLFRONT-08", "SELECT FALSE AND NULL AS a, TRUE OR NULL AS b, NOT NULL AS c", "False|True|NULL")]
    [Arguments("SQLFRONT-08", "SELECT 1 WHERE NULL", "")]
    [Arguments("SQLFRONT-09", "SELECT 2 IN (1, NULL) AS a, NULL IS DISTINCT FROM NULL AS b", "NULL|False")]
    [Arguments("SQLFRONT-10", "SELECT a.id FROM (VALUES (1)) a(id) JOIN (VALUES (1)) b(id) ON a.id = b.id", "1")]
    [Arguments("SELECT-02", "SELECT * EXCLUDE c REPLACE (a + b AS a) RENAME b AS amount FROM (VALUES (1,2,3)) t(a,b,c)", "3|2")]
    [Arguments("SELECT-03", "SELECT 2 * COLUMNS(*) AS 'twice_\\0' FROM (VALUES (1,2)) t(a,b)", "2|4")]
    [Arguments("SELECT-03", "SELECT coalesce(NULL, *COLUMNS(['b','a'])) AS v FROM (VALUES (1,2)) t(a,b)", "2")]
    [Arguments("SELECT-03", "SELECT * FROM (VALUES (1,2),(1,NULL)) t(a,b) WHERE COLUMNS(*) > 0", "1|2")]
    [Arguments("SELECT-05", "SELECT x FROM (VALUES (NULL),(1),(2)) t(x) ORDER BY x DESC", "2;1;NULL")]
    [Arguments("SELECT-05", "SELECT x FROM (VALUES (1),(2),(2),(3)) t(x) ORDER BY x FETCH FIRST 2 ROWS WITH TIES", "1;2;2")]
    [Arguments("SELECT-05", "SELECT x FROM (VALUES (1),(2),(3)) t(x) ORDER BY x LIMIT 1 OFFSET 1", "2")]
    [Arguments("SELECT-06", "SELECT count(*), count(DISTINCT x), min(x) >= 1 AND max(x) <= 5 FROM (SELECT x FROM (VALUES (1),(2),(3),(4),(5)) t(x) USING SAMPLE reservoir(2 ROWS)) s", "2|2|True")]
    [Arguments("SELECT-06", "SELECT x FROM (VALUES (1),(2),(3),(3),(5)) t(x) USING SAMPLE 100% ORDER BY x", "1;2;3;3;5")]
    [Arguments("SELECT-06", "SELECT x FROM (VALUES (1),(2),(3),(4),(5)) t(x) USING SAMPLE reservoir(0 ROWS)", "")]
    [Arguments("SELECT-07", "SELECT (SELECT x FROM (VALUES (1)) t(x) WHERE false) AS v", "NULL")]
    [Arguments("SELECT-07", "SELECT EXISTS (SELECT NULL) AS e", "True")]
    [Arguments("SELECT-07", "SELECT 2 IN (SELECT x FROM (VALUES (1),(NULL)) t(x)) AS p", "NULL")]
    [Arguments("SELECT-07", "SELECT 2 > ALL (SELECT x FROM (VALUES (1)) t(x) WHERE false) AS p", "True")]
    [Arguments("SELECT-08", "SELECT o.k, (SELECT i.v FROM (VALUES (1,10)) i(k,v) WHERE i.k=o.k) AS v FROM (VALUES (1),(2)) o(k) ORDER BY o.k", "1|10;2|NULL")]
    [Arguments("SELECT-09", "WITH q(a) AS MATERIALIZED (SELECT 7) SELECT q.a, r.a FROM q CROSS JOIN q r", "7|7")]
    [Arguments("AGGREGATE-01", "SELECT count(*), sum(x), list(x) FROM (SELECT 1 AS x WHERE false) t", "0|NULL|NULL")]
    [Arguments("AGGREGATE-01", "SELECT count(*), sum(x), list(x) FROM (SELECT 1 AS x WHERE false) t GROUP BY x", "")]
    [Arguments("AGGREGATE-02", "SELECT count(x), count(*), list(x ORDER BY id), sum(x) FILTER (WHERE id > 1) FROM (VALUES (1,NULL),(2,2),(3,4)) t(id,x)", "2|3|[NULL,2,4]|6")]
    [Arguments("AGGREGATE-02", "SELECT sum(id), sum(id) FILTER (WHERE id > 1), count(*) FILTER (WHERE x IS NULL) FROM (VALUES (1,NULL),(2,2),(3,4)) t(id,x)", "6|5|1")]
    [Arguments("AGGREGATE-03", "SELECT a, sum(v), grouping_id(a) AS g FROM (VALUES (NULL,2),('x',3)) t(a,v) GROUP BY GROUPING SETS ((a),()) ORDER BY g, a NULLS FIRST", "NULL|2|0;x|3|0;NULL|5|1")]
    [Arguments(
        "AGGREGATE-03",
        "SELECT a, sum(v), grouping_id(a) AS g FROM (VALUES (NULL,2),('x',3)) t(a,v) GROUP BY GROUPING SETS ((a),(a),()) ORDER BY g, a NULLS FIRST",
        "NULL|2|0;NULL|2|0;x|3|0;x|3|0;NULL|5|1")]
    [Arguments("AGGREGATE-04", "SELECT quantile_disc(x,0.5), quantile_cont(x,0.5), quantile_cont(x,[0.0,0.5,1.0]) FROM (VALUES (1),(2),(9),(10)) t(x)", "2|5.5|[1,5.5,10]")]
    [Arguments(
        "AGGREGATE-05",
        "SELECT id, sum(v) OVER (ORDER BY k) AS s, sum(v) OVER (ORDER BY k,id ROWS UNBOUNDED PRECEDING) AS r FROM (VALUES (1,1,10),(2,1,20),(3,2,30)) t(id,k,v) ORDER BY id",
        "1|30|10;2|30|30;3|60|60")]
    [Arguments(
        "AGGREGATE-06",
        "SELECT id, count(*) OVER (ORDER BY k GROUPS BETWEEN CURRENT ROW AND CURRENT ROW EXCLUDE CURRENT ROW) AS peers, count(*) OVER (ORDER BY k GROUPS "
            + "BETWEEN CURRENT ROW AND CURRENT ROW EXCLUDE TIES) AS self FROM (VALUES (1,1),(2,1),(3,2)) t(id,k) ORDER BY id",
        "1|1|1;2|1|1;3|0|1")]
    [Arguments(
        "AGGREGATE-07",
        "SELECT id, lag(v IGNORE NULLS) OVER (ORDER BY id) AS prev, last_value(v IGNORE NULLS) OVER (ORDER BY id ROWS BETWEEN UNBOUNDED PRECEDING AND "
            + "CURRENT ROW) AS seen FROM (VALUES (1,10),(2,NULL),(3,30)) t(id,v) ORDER BY id",
        "1|NULL|10;2|10|10;3|10|30")]
    [Arguments("AGGREGATE-09", "SELECT k, sum(v) OVER (ORDER BY k RANGE BETWEEN 2 PRECEDING AND CURRENT ROW) AS s FROM (VALUES (1,10),(2,20),(5,50)) t(k,v) ORDER BY k", "1|10;2|30;5|50")]
    [Arguments("OPS-03", "SELECT count, avg, null_percentage FROM (SUMMARIZE SELECT value FROM (VALUES (1),(3),(5),(NULL)) t(value)) s", "4|3|25")]
    public async Task ReturnsExpectedRows(string id, string sql, string expected)
    {
        var actual = await SqlCriterionRows.ReadAsync(new Database().Current, sql);
        await Assert.That((id, actual)).IsEqualTo((id, expected));
    }

    /// <summary>Checks result names separately because quoted dots and quotes are not qualification.</summary>
    /// <param name="id">Criterion.</param>
    /// <param name="sql">Query returning one row.</param>
    /// <param name="expected">Names separated by vertical bars.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SQLFRONT-06", "SELECT 1 AS \"a.b\", 2 AS \"a\"\"b\"", "a.b|a\"b")]
    [Arguments("SELECT-02", "SELECT * EXCLUDE c REPLACE (a + b AS a) RENAME b AS amount FROM (VALUES (1,2,3)) t(a,b,c)", "a|amount")]
    [Arguments("SELECT-03", "SELECT 2 * COLUMNS(*) AS 'twice_\\0' FROM (VALUES (1,2)) t(a,b)", "twice_a|twice_b")]
    public async Task ReturnsExpectedNames(string id, string sql, string expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((id, string.Join('|', row.Keys))).IsEqualTo((id, expected));
    }

    /// <summary>An empty result keeps the schema that a populated result would expose.</summary>
    /// <param name="id">Criterion.</param>
    /// <param name="sql">Query returning no rows.</param>
    /// <param name="expected">Described names separated by commas.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT-02", "SELECT * EXCLUDE c REPLACE (a + b AS a) RENAME b AS amount FROM (VALUES (1,2,3)) t(a,b,c) WHERE false", "a,amount")]
    [Arguments("SELECT-06", "SELECT x FROM (VALUES (1),(2),(3),(4),(5)) t(x) USING SAMPLE reservoir(0 ROWS)", "x")]
    public async Task EmptyResultsKeepNames(string id, string sql, string expected)
    {
        var snapshot = new Database().Current;
        await Assert.That(await SqlCriterionRows.ReadAsync(snapshot, sql)).IsEmpty();
        var names = await SqlCatalogTestHelpers.ReadAsync(snapshot, $"DESCRIBE {sql}");
        await Assert.That((id, names)).IsEqualTo((id, expected));
    }

    /// <summary>Checks the exact failure type, then reuses the same snapshot.</summary>
    /// <param name="id">Criterion.</param>
    /// <param name="sql">Rejected query.</param>
    /// <param name="error">Expected exception type.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SQLFRONT-01", "SELECT 1 /*", typeof(FormatException))]
    [Arguments("SQLFRONT-02", "SELECT '--/*;*/ AS x", typeof(FormatException))]
    [Arguments("SQLFRONT-03", "SELECT $$c;d$ AS z", typeof(FormatException))]
    [Arguments("SQLFRONT-04", "SELECT 'a' 'b'", typeof(FormatException))]
    [Arguments("SQLFRONT-06", "SELECT 1 AS \"a.b", typeof(FormatException))]
    [Arguments("SQLFRONT-07", "SELECT (1 + 2 * 3 AS x", typeof(FormatException))]
    [Arguments("SQLFRONT-08", "SELECT FALSE AND AS a", typeof(FormatException))]
    [Arguments("SQLFRONT-09", "SELECT 2 IN (1, ) AS a", typeof(FormatException))]
    [Arguments("SQLFRONT-10", "SELECT id FROM (VALUES (1)) a(id) JOIN (VALUES (1)) b(id) ON a.id = b.id", typeof(ArgumentException))]
    [Arguments("SELECT-07", "SELECT (SELECT x FROM (VALUES (1),(2)) t(x)) AS v", typeof(InvalidOperationException))]
    [Arguments("SELECT-09", "WITH q(a,b) AS MATERIALIZED (SELECT 7) SELECT a FROM q", typeof(FormatException))]
    [Arguments("AGGREGATE-01", "SELECT sum() FROM (SELECT 1 AS x WHERE false) t", typeof(FormatException))]
    [Arguments("AGGREGATE-04", "SELECT quantile_cont(x,1.1) FROM (VALUES (1),(2),(9),(10)) t(x)", typeof(FormatException))]
    [Arguments("AGGREGATE-09", "SELECT k, sum(v) OVER (ORDER BY k,v RANGE BETWEEN 2 PRECEDING AND CURRENT ROW) AS s FROM (VALUES (1,10),(2,20),(5,50)) t(k,v)", typeof(FormatException))]
    public async Task RejectsInvalidQuery(string id, string sql, Type error)
    {
        var snapshot = new Database().Current;
        var thrown = await Assert.That(async () => await SqlCriterionRows.ReadAsync(snapshot, sql)).Throws<Exception>();
        await Assert.That((id, thrown!.GetType())).IsEqualTo((id, error));
        await Assert.That(await SqlCriterionRows.ReadAsync(snapshot, "SELECT 1")).IsEqualTo("1");
    }

    /// <summary>SELECT-05 rejects a negative limit while binding, before any row can be requested.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NegativeLimitFailsBeforeEnumeration()
    {
        var snapshot = new Database().Current;
        await Assert.That(() => snapshot.QuerySql("SELECT x FROM (VALUES (1),(2)) t(x) ORDER BY x LIMIT -1", CancellationToken.None))
            .Throws<FormatException>();
    }
}
