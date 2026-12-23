// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aggregate counts when file-level Parquet scans exclude row groups.</summary>
public sealed class FileParquetPruneCountTests
{
    /// <summary>Checks empty and partial counts with pruning enabled and disabled.</summary>
    /// <param name="predicate">Physical integer predicate.</param>
    /// <param name="expected">Expected result count.</param>
    /// <param name="enabled">Whether row-group pruning is enabled.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("x > 5", 2L, true)]
    [Arguments("x > 5", 2L, false)]
    [Arguments("x > 99", 0L, true)]
    [Arguments("x > 99", 0L, false)]
    public async Task CountReflectsResidualRows(string predicate, long expected, bool enabled)
    {
        using var root = new TransferRoot();
        await WriteAsync(root.Combine("counts.parquet"));
        var decisions = new List<bool>();
        var options = new FileQueryOptions(0)
        {
            ParquetScan = new ParquetScanOptions
            {
                EnableRowGroupPruning = enabled,
                RowGroupVisited = (_, skipped) => decisions.Add(skipped),
            },
        };
        var sql = $"SELECT COUNT(*) AS n FROM read_parquet('counts.parquet') WHERE {predicate}";
        var row = await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(expected);
        const int groups = 2;
        await Assert.That(decisions.Count).IsEqualTo(groups);
        await Assert.That(decisions[0]).IsEqualTo(enabled);
        await Assert.That(decisions[1]).IsEqualTo(enabled && expected == 0);
    }

    /// <summary>Creates two disjoint two-row integer groups.</summary>
    /// <param name="path">Output path.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string path)
    {
        const int groupSize = 2;
        const int upperFirst = 10;
        const int upperLast = 11;
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["x"] = 1 },
            new Dictionary<string, object?> { ["x"] = groupSize },
            new Dictionary<string, object?> { ["x"] = upperFirst },
            new Dictionary<string, object?> { ["x"] = upperLast },
        ];
        var schema = new Dictionary<string, Type> { ["x"] = typeof(int) };
        await using var output = File.Create(path);
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, output, new ParquetWriteOptions { RowGroupSize = groupSize }, CancellationToken.None);
    }
}
