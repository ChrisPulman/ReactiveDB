// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks weighted means on direct and computed numeric batches.</summary>
public sealed class SqlWeightedBatchTests
{
    /// <summary>Checks independent masks and shared aliases alongside exact statistics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedGroupsAsync()
    {
        var db = await CreateAsync();
        const string query = "SELECT g,WEIGHTED_AVG(x,w) AS a,WAVG(x,w) AS b,VAR_POP(x) AS v,COVAR_POP(x,w) AS c, "
            + "WAVG(x,w) FILTER (WHERE w > 1) AS f FROM t WHERE g > 0 GROUP BY g";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.FilteredLocalGrouped);
        await Assert.That(result).IsEqualTo(
            "g=Int32:1;a=Double:3.5;b=Double:3.5;v=Double:1;c=Double:1;f=Double:4;\ng=Int32:2;a=:;b=:;v=Double:0;c=:;f=:;\n");
    }

    /// <summary>Checks mixed widths and storage kinds in both directions.</summary>
    /// <param name="terms">Value and weight expressions.</param>
    /// <param name="expected">Rendered weighted mean.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("d,b", "3.5")]
    [Arguments("x,d", "3.3333333333333335")]
    [Arguments("b,w", "2.5")]
    [Arguments("x,w", "3.5")]
    public async Task NumericSlotsAsync(string terms, string expected)
    {
        var db = await CreateAsync();
        var sql = $"SELECT WAVG({terms}) AS r FROM t WHERE g = 1";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo($"r=Double:{expected};\n");
    }

    /// <summary>Checks empty input, zero weights and computed arguments with independent masks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComputedWeightsAsync()
    {
        var db = await CreateAsync();
        const string query = "SELECT WAVG(x + 1,w * 2) FILTER (WHERE g = 1) AS a, WAVG(x,w - w) AS z, WAVG(x,w - 2) AS i FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, "scan, aggregate filter, computed input, aggregate");
        await Assert.That(result).IsEqualTo("a=Double:4.5;z=Double:NaN;i=Double:Infinity;\n");
        var empty = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT WAVG(x,w) AS r FROM t WHERE g < 0", SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(empty).IsEqualTo("r=:;\n");
    }

    /// <summary>Preserves small terms across a batch boundary and introduces a later group.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompensatedGroupsAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, x DOUBLE, w DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,10000000000000000,1),(1,1,1)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t SELECT 1 AS g,NULL AS x,1 AS w FROM range(2046)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,-10000000000000000,1),(2,7,2)", CancellationToken.None);
        const string query = "SELECT g,WAVG(x,w) AS r FROM t GROUP BY g";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, query, SqlVectorizedFixture.Grouped);
        await Assert.That(result).IsEqualTo("g=Int32:1;r=Double:0.3333333333333333;\ng=Int32:2;r=Double:7;\n");
    }

    /// <summary>Rejects nonnumeric argument slots before processing any rows.</summary>
    /// <param name="terms">Unsupported value or weight.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("flag,w")]
    [Arguments("w,flag")]
    [Arguments("name,w")]
    public async Task NonNumericSlotsAsync(string terms)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (flag BOOLEAN,w INTEGER,name VARCHAR)", CancellationToken.None);
        var rows = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT WAVG({terms}) AS r FROM t", SqlVectorizedFixture.None);
        await Assert.That(rows).IsEqualTo("r=:;\n");
    }

    /// <summary>Creates one complete and one incomplete group.</summary>
    /// <returns>Test database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, x INTEGER, w INTEGER, d DOUBLE, b BIGINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1,2,1,2,1),(1,4,3,4,3),(2,5,NULL,NULL,1),(2,NULL,1,3,NULL)", CancellationToken.None);
        return db;
    }
}
