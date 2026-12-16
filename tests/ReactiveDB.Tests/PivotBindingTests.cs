// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks axis domains, grouping and malformed pivots.</summary>
public sealed class PivotBindingTests
{
    /// <summary>Verifies row keys with no expansion dimension.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupOnly()
    {
        const string grouped = "PIVOT_WIDER (VALUES ('x'),('x')) t(g) GROUP BY g";
        const long two = 2;
        await GroupingAssertions.CheckAsync(grouped, [["x", two]]);
        const string measured = "PIVOT (VALUES (1)) t(n) USING SUM(n) AS total";
        await GroupingAssertions.CheckAsync(measured, [[1M]]);
    }

    /// <summary>Resolves standard consecutive axes and aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StandardAxes()
    {
        const string sql = "FROM (VALUES ('x','a',1,4)) t(g,k,p,n) PIVOT (SUM(n) FOR k IN ('a','b') p IN (1,2) GROUP BY g)";
        const decimal four = 4;
        await GroupingAssertions.CheckAsync(sql, [["x", four, null, null, null]]);
    }

    /// <summary>Includes nulls only for an explicitly named category.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Nulls()
    {
        const string source = "PIVOT (VALUES ('a'),(NULL),('x')) t(k) ON k";
        await GroupingAssertions.CheckAsync(source, [[1L, 1L]]);
        await GroupingAssertions.CheckAsync($"{source} IN (NULL, 'a')", [[1L, 1L]]);
    }

    /// <summary>Disambiguates labels without merging distinct values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Collision()
    {
        const string sql = "PIVOT (VALUES ('a'), ('A')) t(k) ON k";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["a_1"]).IsEqualTo(1L);
        const string measures = "PIVOT (VALUES ('a',1)) t(k,n) ON k USING SUM(n), COUNT(*)";
        await GroupingAssertions.CheckAsync(measures, [[1M, 1L]]);
    }

    /// <summary>Skips a column identifier that shares the keyword spelling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Identifier() =>
        GroupingAssertions.CheckAsync("SELECT pivot FROM (VALUES (1)) t(pivot)", [[1]]);

    /// <summary>Rejects invalid pivot syntax and unbounded output width.</summary>
    /// <param name="sql">Malformed statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("PIVOT t")]
    [Arguments("PIVOT t GROUP BY")]
    [Arguments("PIVOT t GROUP bad")]
    [Arguments("PIVOT t GROUP BYX")]
    [Arguments("SELECT 1 PIVOT (COUNT(*) FOR k IN (1))")]
    [Arguments("FROM t PIVOT (COUNT(*))")]
    [Arguments("FROM t PIVOT (COUNT(*) FOR k)")]
    [Arguments("FROM t PIVOT (COUNT(*) FOR k IN 1)")]
    [Arguments("PIVOT range(1) t(i) ON i IN 1")]
    [Arguments("PIVOT range(1) t(i) ON i IN (1) bogus")]
    [Arguments("PIVOT range(1) t(i) ON i IN (1,1)")]
    [Arguments("PIVOT range(1) t(i) ON i IN (bad + 1)")]
    [Arguments("PIVOT range(317) t(i) ON i, i")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync()).Throws<FormatException>();

    /// <summary>Rejects missing row keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownGroup()
    {
        const string sql = "PIVOT range(1) t(i) ON i GROUP BY bad";
        await Assert.That(static () => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<ArgumentException>();
    }
}
