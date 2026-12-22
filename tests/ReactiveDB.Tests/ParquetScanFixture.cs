// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares row-group pruning against a scan with pruning disabled.</summary>
internal static class ParquetScanFixture
{
    /// <summary>Checks selected values and every group decision on the exact-bound fixture.</summary>
    /// <param name="predicate">SQL predicate over x.</param>
    /// <param name="decisions">Expected decisions in group order: S for skipped and R for read.</param>
    /// <returns>A task representing the asynchronous verification.</returns>
    internal static async Task CheckAsync(string predicate, string decisions)
    {
        var sql = $"SELECT x FROM read_parquet('input') WHERE {predicate}";
        var optimizedVisits = new List<(int Index, bool Skipped)>();
        var controlVisits = new List<(int Index, bool Skipped)>();
        await using var optimized = ParquetPruningTests.CreateExactFixture();
        await using var control = ParquetPruningTests.CreateExactFixture();
        var optimizedOptions = new ParquetScanOptions { EnableRowGroupPruning = true, RowGroupVisited = (index, skipped) => optimizedVisits.Add((index, skipped)) };
        var controlOptions = new ParquetScanOptions { EnableRowGroupPruning = false, RowGroupVisited = (index, skipped) => controlVisits.Add((index, skipped)) };
        var pruned = await optimized.QueryParquetAsync(sql, null, optimizedOptions, CancellationToken.None).ToArrayAsync();
        var unpruned = await control.QueryParquetAsync(sql, null, controlOptions, CancellationToken.None).ToArrayAsync();

        await Assert.That(pruned.Length).IsEqualTo(unpruned.Length);
        for (var index = 0; index < pruned.Length; index++)
        {
            await Assert.That(pruned[index]["x"]).IsEqualTo(unpruned[index]["x"]);
        }

        await Assert.That(optimizedVisits.Count).IsEqualTo(decisions.Length);
        await Assert.That(controlVisits.Count).IsEqualTo(decisions.Length);
        for (var index = 0; index < decisions.Length; index++)
        {
            await Assert.That(decisions[index] is 'S' or 'R').IsTrue();
            await Assert.That(optimizedVisits[index]).IsEqualTo((index, decisions[index] == 'S'));
            await Assert.That(controlVisits[index]).IsEqualTo((index, false));
        }

        await Assert.That(optimized.CanRead).IsTrue();
        await Assert.That(control.CanRead).IsTrue();
    }
}
