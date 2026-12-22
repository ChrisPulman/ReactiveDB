// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent text function masks for aggregate-local filters.</summary>
public sealed class VectorTextAggregateFilterTests
{
    /// <summary>Independent text predicates shared by global and grouped tests.</summary>
    private const string Reductions = "COUNT(*) AS n, COUNT(*) FILTER (WHERE starts_with(s, 'a')) AS pref, "
        + "COUNT(*) FILTER (WHERE ends_with(s, 'x')) AS suff, COUNT(*) FILTER (WHERE contains(s, p)) AS inside, "
        + "COUNT(*) FILTER (WHERE length(s) >= 4) AS long_count, COUNT(*) FILTER (WHERE strpos(s, p) = 1) AS pos, "
        + "COUNT(DISTINCT s) FILTER (WHERE prefix(s, 'a')) AS unique_count, MIN(s) FILTER (WHERE instr(s, 'x') > 0) AS min_x";

    /// <summary>Number of groups in the fixture.</summary>
    private const int GroupCount = 3;

    /// <summary>Computes independent masks before global reductions, with or without an outer selection.</summary>
    /// <param name="outerFilter">Whether to exclude the first two rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GlobalFilters(bool outerFilter)
    {
        var database = await CreateAsync();
        var where = outerFilter ? " WHERE id >= 3" : string.Empty;
        var sql = $"SELECT {Reductions} FROM t{where}";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            sql,
            outerFilter ? SqlVectorizedFixture.FilteredLocalAggregate : SqlVectorizedFixture.LocalAggregate);
        var expected = outerFilter
            ? "n=Int64:7;pref=Int64:0;suff=Int64:1;inside=Int64:2;long_count=Int64:2;pos=Int64:1;unique_count=Int64:0;min_x=String:box;\n"
            : "n=Int64:9;pref=Int64:2;suff=Int64:2;inside=Int64:3;long_count=Int64:3;pos=Int64:2;unique_count=Int64:2;min_x=String:ax;\n";
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Retains groups with no local matches after an optional outer filter.</summary>
    /// <param name="outerFilter">Whether to exclude the first two rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GroupedFilters(bool outerFilter)
    {
        var database = await CreateAsync();
        var where = outerFilter ? " WHERE id >= 3" : string.Empty;
        var sql = $"SELECT g, {Reductions} FROM t{where} GROUP BY g";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            sql,
            outerFilter ? SqlVectorizedFixture.FilteredLocalGrouped : SqlVectorizedFixture.LocalGrouped);
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(GroupCount);
        var groupA = outerFilter
            ? "g=String:a;n=Int64:2;pref=Int64:0;suff=Int64:0;inside=Int64:0;long_count=Int64:1;pos=Int64:0;unique_count=Int64:0;min_x=:;"
            : "g=String:a;n=Int64:4;pref=Int64:2;suff=Int64:1;inside=Int64:1;long_count=Int64:2;pos=Int64:1;unique_count=Int64:2;min_x=String:ax;";
        const string groupB = "g=String:b;n=Int64:3;pref=Int64:0;suff=Int64:1;inside=Int64:2;long_count=Int64:1;pos=Int64:1;unique_count=Int64:0;min_x=String:box;";
        const string groupC = "g=String:c;n=Int64:2;pref=Int64:0;suff=Int64:0;inside=Int64:0;long_count=Int64:0;pos=Int64:0;unique_count=Int64:0;min_x=:;";
        await Assert.That(result.Contains(groupA, StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains(groupB, StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains(groupC, StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Creates nullable text columns, independent needles and groups without local matches.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, g VARCHAR, s VARCHAR, p VARCHAR)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t VALUES (1,'a','apple','a'), (2,'a','ax','z'), (3,'a',NULL,'a'), (4,'a','beta',NULL), "
            + "(5,'b','beta','b'), (6,'b','box','o'), (7,'b',NULL,'b'), (8,'c','','z'), (9,'c',NULL,NULL)",
            CancellationToken.None);
        return database;
    }
}
