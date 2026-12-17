// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises source-first query blocks and their composition.</summary>
public sealed class FromFirstTests
{
    /// <summary>Second input value.</summary>
    private const long Two = 2;

    /// <summary>Third input value.</summary>
    private const long Three = 3;

    /// <summary>Largest projected value.</summary>
    private const long Four = 4;

    /// <summary>Checks explicit projections and implicit wildcards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Projections()
    {
        await GroupingAssertions.CheckAsync("FROM range(4) t(n) SELECT n + 1 AS value WHERE n > 1 ORDER BY value DESC", [[Four], [Three]]);
        await GroupingAssertions.CheckAsync("FROM range(4) t(n) WHERE n > 1 ORDER BY n", [[Two], [Three]]);
        await GroupingAssertions.CheckAsync("FROM range(2) t(n)", [[0L], [1L]]);
    }

    /// <summary>Checks nested sources, CTEs and joins in source-first blocks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Composition()
    {
        await GroupingAssertions.CheckAsync("FROM (FROM range(3) t(n) SELECT n WHERE n > 0) d SELECT n ORDER BY n", [[1L], [Two]]);
        await GroupingAssertions.CheckAsync("WITH valueset AS (FROM range(3) t(n) SELECT n WHERE n > 0) FROM valueset SELECT n ORDER BY n DESC", [[Two], [1L]]);
        await GroupingAssertions.CheckAsync("FROM range(3) l(a) JOIN range(3) r(b) ON a=b SELECT a, b WHERE a=1", [[1L, 1L]]);
        await GroupingAssertions.CheckAsync("SELECT n FROM (FROM range(2) t(n) WHERE n=1) d", [[1L]]);
    }

    /// <summary>Checks grouping, windows, distinct values and pagination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Operators()
    {
        await GroupingAssertions.CheckAsync("FROM range(4) t(n) SELECT n % 2 AS parity, COUNT(*) AS total GROUP BY n % 2 HAVING COUNT(*) > 1 ORDER BY parity", [[0L, Two], [1L, Two]]);
        await GroupingAssertions.CheckAsync("FROM range(3) t(n) SELECT n, ROW_NUMBER() OVER (ORDER BY n) AS position WHERE n > 0 ORDER BY n", [[1L, 1L], [Two, Two]]);
        await GroupingAssertions.CheckAsync("FROM range(4) t(n) SELECT DISTINCT n % 2 AS parity ORDER BY parity", [[0L], [1L]]);
        await GroupingAssertions.CheckAsync("FROM range(4) t(n) SELECT n ORDER BY n DESC LIMIT 1 OFFSET 1", [[Two]]);
    }

    /// <summary>Checks set operators with both query-block spellings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SetOperations()
    {
        await GroupingAssertions.CheckAsync("FROM range(2) t(n) SELECT n UNION SELECT CAST(2 AS BIGINT) AS n ORDER BY n", [[0L], [1L], [Two]]);
        await GroupingAssertions.CheckAsync("SELECT CAST(0 AS BIGINT) AS n UNION ALL FROM range(2) t(n) SELECT n ORDER BY n", [[0L], [0L], [1L]]);
        await GroupingAssertions.CheckAsync("FROM range(3) t(n) SELECT n EXCEPT FROM range(2) t(n) SELECT n", [[Two]]);
        await GroupingAssertions.CheckAsync("FROM range(3) t(n) SELECT n INTERSECT FROM range(2) t(n) SELECT n ORDER BY n", [[0L], [1L]]);
    }

    /// <summary>Checks value and type equivalence with ordinary mixed-width set operands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedWidthUnion()
    {
        const string regular = "SELECT n FROM range(2) t(n) UNION SELECT 2 AS n ORDER BY n";
        const string inverted = "FROM range(2) t(n) SELECT n UNION SELECT 2 AS n ORDER BY n";
        var snapshot = new Database().Current;
        var expected = await snapshot.QuerySql(regular, CancellationToken.None).ToArrayAsync();
        var actual = await snapshot.QuerySql(inverted, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < actual.Length; index++)
        {
            await Assert.That(actual[index]["n"]).IsEqualTo(expected[index]["n"]);
        }
    }

    /// <summary>Resolves registered tables through the catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamedTable()
    {
        var database = new Database();
        var definition = new TableDefinition<long, long>("numbers", static value => value).WithColumn("n", static value => value);
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(definition).InsertAsync([1L, Two, Three], token);
            },
            CancellationToken.None);
        var rows = await database.Current.QuerySql("FROM numbers SELECT n + 1 AS value WHERE n=2", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["value"]).IsEqualTo(Three);
    }

    /// <summary>Rejects incomplete and duplicate source clauses.</summary>
    /// <param name="sql">Malformed statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("FROM")]
    [Arguments("FROMx")]
    [Arguments("FROM range(2) SELECT 1 SELECT 2")]
    [Arguments("FROM SELECT 1")]
    [Arguments("FROM range(2) SELECT")]
    [Arguments("FROM range(2) t(n) SELECT n FROM range(2)")]
    [Arguments("FROM range(2) t(n) FROM range(2)")]
    [Arguments("FROM range(2) t(n) WHERE")]
    public async Task Malformed(string sql) =>
        await Assert.That(() => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<FormatException>();
}
