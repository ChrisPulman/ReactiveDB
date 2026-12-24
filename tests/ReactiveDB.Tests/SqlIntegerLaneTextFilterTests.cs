// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks filtered distinct text keys across SQL execution modes.</summary>
public sealed class SqlIntegerLaneTextFilterTests
{
    /// <summary>Expected lowering for a filtered distinct projection.</summary>
    private const string FilteredDistinctPlan = "scan, filter, distinct, projection";

    /// <summary>Number of generated rows, crossing a scan batch boundary.</summary>
    private const int GeneratedRowCount = 2049;

    /// <summary>Expected distinct non-null values in the fixture.</summary>
    private static readonly string[] NonNullValues = ["s=String:x;", "s=String:;", "s=String:alpha;", "s=String:alpine;", "s=String:beta;", "s=String:X;"];

    /// <summary>Null filtering retains each distinct non-null string across scan batches.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DistinctNonNullTextMatchesAllExecutionModes()
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT DISTINCT s FROM t WHERE s IS NOT NULL", FilteredDistinctPlan);
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            .IsEquivalentTo(NonNullValues);
    }

    /// <summary>Text comparisons and patterns filter the same slot used as the distinct key.</summary>
    /// <param name="predicate">The supported text predicate.</param>
    /// <param name="expected">The expected distinct rendered rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("s = 'x'", "s=String:x;")]
    [Arguments("s = 'missing'", "")]
    [Arguments("s <> 'x' AND s >= 'alpha' AND s < 'c'", "s=String:alpha;\ns=String:alpine;\ns=String:beta;")]
    [Arguments("s LIKE 'al%'", "s=String:alpha;\ns=String:alpine;")]
    [Arguments("s IS NOT DISTINCT FROM 'X'", "s=String:X;")]
    public async Task DistinctTextPredicatesMatchAllExecutionModes(string predicate, string expected)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, $"SELECT DISTINCT s FROM t WHERE {predicate}", FilteredDistinctPlan);
        await Assert.That(result.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            .IsEquivalentTo(expected.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>Creates generated rows and adds null, empty, duplicate, case-sensitive and varied text keys.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = await SqlVectorizedFixture.CreateAsync(GeneratedRowCount);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (NULL, NULL, NULL, NULL, NULL, NULL, NULL), "
            + "(NULL, NULL, NULL, NULL, NULL, NULL, ''), (NULL, NULL, NULL, NULL, NULL, NULL, 'alpha'), "
            + "(NULL, NULL, NULL, NULL, NULL, NULL, 'alpha'), (NULL, NULL, NULL, NULL, NULL, NULL, 'alpine'), "
            + "(NULL, NULL, NULL, NULL, NULL, NULL, 'beta'), (NULL, NULL, NULL, NULL, NULL, NULL, 'X')",
            CancellationToken.None);
        return db;
    }
}
