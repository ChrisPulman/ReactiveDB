// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks sorted computed DOUBLE projections across vector batches.</summary>
public sealed class SqlVectorizedComputedDoubleSortTests
{
    /// <summary>Rows generated across more than two scan batches.</summary>
    private const int RowCount = 5000;

    /// <summary>Rows retained by the filtered queries.</summary>
    private const int FilteredCount = 3976;

    /// <summary>Plan for an unfiltered full sort.</summary>
    private const string SortPlan = "scan, sort, computed projection";

    /// <summary>Plan for a filtered full sort.</summary>
    private const string FilteredPlan = "scan, filter, sort, computed projection";

    /// <summary>Computed values retain their row and null association for integer and text sort keys.</summary>
    /// <param name="order">Direct sort key and null ordering.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("k ASC NULLS LAST, id ASC")]
    [Arguments("k DESC NULLS FIRST, id ASC")]
    [Arguments("label ASC NULLS LAST, id ASC")]
    [Arguments("label DESC NULLS FIRST, id ASC")]
    public async Task SortedProjectionMatchesRowEngine(string order)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, k INTEGER, label VARCHAR, d DOUBLE)", token);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 11 = 0 THEN NULL ELSE i END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE CAST(i AS VARCHAR) END, "
            + "CASE WHEN i % 7 = 0 THEN NULL ELSE i * 0.25 END FROM range(5000) r(i)", token);
        const string selection = "SELECT id, k, label, d + d AS value FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"{selection} ORDER BY {order}", SortPlan);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(RowCount);
        await Assert.That(result.Contains("value=:;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("id=Int32:1;k=Int32:1;label=String:1;value=Double:0.5;", StringComparison.Ordinal)).IsTrue();

        var filtered = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"{selection} WHERE id >= 1024 ORDER BY {order}",
            FilteredPlan);
        await Assert.That(filtered.StartsWith('!')).IsFalse();
        await Assert.That(filtered.AsSpan().Count('\n')).IsEqualTo(FilteredCount);
        await Assert.That(filtered.Contains("value=:;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(filtered.Contains("value=Double:", StringComparison.Ordinal)).IsTrue();
    }
}
