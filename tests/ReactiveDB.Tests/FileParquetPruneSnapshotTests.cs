// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks snapshot file queries retain residual filtering and explicit pruning controls.</summary>
public sealed class FileParquetPruneSnapshotTests
{
    /// <summary>Matching second row-group value.</summary>
    private const int Match = 42;

    /// <summary>Expected number of visited groups.</summary>
    private const int GroupCount = 2;

    /// <summary>Physical integer column.</summary>
    private const string Column = "x";

    /// <summary>Snapshot overloads expose pruning decisions and disabled or unsupported queries retain all groups.</summary>
    /// <param name="predicate">Supported physical comparison or unsupported expression.</param>
    /// <param name="enabled">Whether pruning is enabled.</param>
    /// <param name="skipFirst">Whether the first group can be excluded.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("x = 42", true, true)]
    [Arguments("x = 42", false, false)]
    [Arguments("abs(x) = 42", true, false)]
    [Arguments("x + 1 = 43", true, false)]
    public async Task SnapshotQueriesHonorPruningAndFallback(string predicate, bool enabled, bool skipFirst)
    {
        using var root = new TransferRoot();
        await WriteAsync(root.Combine("a.parquet"));
        var database = new Database();
        var snapshot = database.Current;
        var decisions = new List<(int Index, bool Skipped)>();
        var options = new FileQueryOptions(0)
        {
            ParquetScan = new ParquetScanOptions
            {
                EnableRowGroupPruning = enabled,
                RowGroupVisited = (index, skipped) => decisions.Add((index, skipped)),
            },
        };
        var rows = await snapshot.QueryFilesSqlAsync(
            $"SELECT x FROM read_parquet('a.parquet') WHERE {predicate}",
            root.Path,
            options,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Column]).IsEqualTo(Match);
        await Assert.That(decisions.Count).IsEqualTo(GroupCount);
        await Assert.That(decisions[0]).IsEqualTo((0, skipFirst));
        await Assert.That(decisions[1]).IsEqualTo((1, false));
    }

    /// <summary>Writes one matching and one disjoint row group.</summary>
    /// <param name="path">Temporary Parquet path.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string path)
    {
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { [Column] = 1 },
            new Dictionary<string, object?> { [Column] = Match },
        ];
        await using var output = File.Create(path);
        _ = await Parquet.WriteAsync(
            rows.ToAsyncEnumerable(),
            new Dictionary<string, Type> { [Column] = typeof(int) },
            output,
            new ParquetWriteOptions { RowGroupSize = 1 },
            CancellationToken.None);
    }
}
