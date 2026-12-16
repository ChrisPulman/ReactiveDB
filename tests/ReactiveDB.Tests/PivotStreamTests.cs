// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Checks sparse typed pivots and SQL category combinations.</summary>
public sealed class PivotStreamTests
{
    /// <summary>Checks independent accumulators per subscription and cell.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SparseRows()
    {
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        (int Region, string Month)[] input = [(1, "jan"), (1, "jan"), (0, "feb")];
        var totals = input.ToAsyncEnumerable().Pivot(static x => x.Region, static x => x.Month, static () => 0, static (count, _) => count + 1, producer.Token);
        var rows = await totals.ToArrayAsync(consumer.Token);
        const int two = 2;
        await Assert.That(rows.Length).IsEqualTo(two);
        await Assert.That(rows[0].Key).IsEqualTo(1);
        await Assert.That(rows[0].Cells["jan"]).IsEqualTo(two);
        await Assert.That(rows[1].Cells.ContainsKey("jan")).IsFalse();
        var replay = await totals.ToSignal().CollectArrayAsync();
        await Assert.That(ReferenceEquals(rows[0].Cells, replay[0].Cells)).IsFalse();
    }

    /// <summary>Combines explicit and discovered columns while skipping incomplete tuples.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncompleteAxis()
    {
        const string sql = "PIVOT (SELECT i AS k, i + 1 AS n FROM range(2) t(i)) d ON k IN (0), n";
        await GroupingAssertions.CheckAsync(sql, [[1L, 0L]]);
    }
}
