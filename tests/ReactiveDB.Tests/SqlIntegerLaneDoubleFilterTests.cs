// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks filtered distinct double keys across SQL execution modes.</summary>
public sealed class SqlIntegerLaneDoubleFilterTests
{
    /// <summary>Expected lowering for a filtered distinct projection.</summary>
    private const string FilteredDistinctPlan = "scan, filter, distinct, projection";

    /// <summary>Filters the same nullable double slot that supplies the distinct key.</summary>
    /// <param name="predicate">A supported double predicate.</param>
    /// <param name="expected">The expected distinct rendered rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("d IS NULL", "d=:;")]
    [Arguments("d IS NOT NULL", "d=Double:-2.5;\nd=Double:-1;\nd=Double:0;\nd=Double:0.5;\nd=Double:2.5;\nd=Double:4;")]
    [Arguments("d = 0.5", "d=Double:0.5;")]
    [Arguments("d = 9.0", "")]
    [Arguments("d <> 0.5", "d=Double:-2.5;\nd=Double:-1;\nd=Double:0;\nd=Double:2.5;\nd=Double:4;")]
    [Arguments("d >= -1.0 AND d < 2.5", "d=Double:-1;\nd=Double:0;\nd=Double:0.5;")]
    [Arguments("d IS NULL OR d > 2.5", "d=:;\nd=Double:4;")]
    public async Task DistinctDoublePredicatesMatchAllExecutionModes(string predicate, string expected)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT DISTINCT d FROM t WHERE {predicate}", FilteredDistinctPlan);
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            .IsEquivalentTo(expected.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Creates duplicate null and finite double values on both sides of the filters.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL), (-2.5), (-1.0), (0.0), (0.5), (2.5), (4.0), "
            + "(NULL), (-2.5), (0.0), (0.5), (2.5), (4.0)",
            CancellationToken.None);
        return db;
    }
}
