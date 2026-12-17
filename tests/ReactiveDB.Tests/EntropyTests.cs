// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks frequency reductions in scalar, grouped and window queries.</summary>
public sealed class EntropyTests
{
    /// <summary>Computes information content from accepted non-null observations.</summary>
    /// <param name="sql">Query producing a single metric.</param>
    /// <param name="expected">Entropy in bits.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT entropy(i) AS bits FROM range(0) t(i)", 0D)]
    [Arguments("SELECT entropy(i) AS bits FROM range(8,0,-1) t(i)", 3D)]
    [Arguments("SELECT entropy(i) AS bits FROM (VALUES (NULL),(NULL)) t(i)", 0D)]
    [Arguments("SELECT entropy(i ORDER BY i) AS bits FROM (VALUES ('a'),('a'),('b'),('c'),(NULL)) t(i)", 1.5D)]
    [Arguments("SELECT entropy(DISTINCT i) AS bits FROM (VALUES (1),(1),(2)) t(i)", 1D)]
    [Arguments("SELECT entropy(i) FILTER (WHERE i < 2) AS bits FROM range(4) t(i)", 1D)]
    [Arguments("SELECT list_entropy([]) AS bits", 0D)]
    [Arguments("SELECT list_entropy([[1],[1],[2],[3]]) AS bits", 1.5D)]
    [Arguments("SELECT list_aggregate([1, NULL, 1], 'entropy') AS bits", 0D)]
    [Arguments("SELECT entropy(i + 1) AS bits FROM range(8) t(i)", 3D)]
    [Arguments("SELECT entropy(v) AS bits FROM (VALUES ('A',1),('A',1),('A',2),('A',3)) t(k,v) GROUP BY k", 1.5D)]
    public async Task Distribution(string sql, double expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["bits"]).IsEqualTo(expected);
    }

    /// <summary>Distinguishes an absent list from an empty list and rejects wildcard arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidInputs()
    {
        var row = await new Database().Current.QuerySql("SELECT list_entropy(NULL) AS bits", CancellationToken.None).SingleAsync();
        await Assert.That(row["bits"]).IsNull();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT entropy(*) FROM range(2)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Recomputes frequencies when an observation leaves a frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Frames()
    {
        const string sql = "SELECT i, entropy(v) OVER (ORDER BY i ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS bits FROM (VALUES (1,1),(2,2),(3,2)) t(i,v) ORDER BY i";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["bits"]).IsEqualTo(0D);
        await Assert.That(rows[1]["bits"]).IsEqualTo(1D);
        await Assert.That(rows[2]["bits"]).IsEqualTo(0D);
    }
}
