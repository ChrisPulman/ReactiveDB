// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks file pruning preserves compound nullable residuals and global ordering.</summary>
public sealed class FileParquetPruneResidualTests
{
    /// <summary>Rows per physical row group.</summary>
    private const int GroupSize = 3;

    /// <summary>Bloom filter byte size.</summary>
    private const int BloomBytes = 32;

    /// <summary>Compound membership and nullable residual query.</summary>
    private const string Query = "SELECT x,y FROM read_parquet('*.parquet')"
        + " WHERE x IN (2,3,21) AND (y >= 2 OR y = 0) ORDER BY x";

    /// <summary>Bloom exclusion and row residuals agree with an unpruned scan across independently ordered files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullableResidualAndGlobalOrderSurviveBloomPruningAsync()
    {
        using var root = new TransferRoot();
        await WriteAsync(root.Combine("a.parquet"), false);
        await WriteAsync(root.Combine("b.parquet"), true);
        var decisions = new List<bool>();
        var scan = new ParquetScanOptions { RowGroupVisited = (_, skipped) => decisions.Add(skipped) };
        var options = new FileQueryOptions(0) { ParquetScan = scan };
        var optimized = await root.Database.QueryFilesSqlAsync(Query, options, CancellationToken.None).ToArrayAsync();
        var unpruned = new FileQueryOptions(0) { ParquetScan = new() { EnableRowGroupPruning = false } };
        var reference = await root.Database.QueryFilesSqlAsync(Query, unpruned, CancellationToken.None).ToArrayAsync();
        const int count = 2;
        await Assert.That(optimized.Length).IsEqualTo(count);
        await Assert.That(reference.Length).IsEqualTo(count);
        await Assert.That(optimized[0]["x"]).IsEqualTo(count);
        await Assert.That(optimized[1]["x"]).IsEqualTo(GroupSize);
        for (var index = 0; index < optimized.Length; index++)
        {
            await Assert.That(optimized[index]["x"]).IsEqualTo(reference[index]["x"]);
            await Assert.That(optimized[index]["y"]).IsEqualTo(reference[index]["y"]);
        }

        await Assert.That(decisions.Contains(true)).IsTrue();
        await Assert.That(decisions.Contains(false)).IsTrue();
    }

    /// <summary>Creates groups whose broad statistics overlap membership probes but absent terms permit Bloom exclusion.</summary>
    /// <param name="path">Output fixture path.</param>
    /// <param name="second">Whether to emit the second file.</param>
    /// <returns>Fixture creation completion.</returns>
    private static async Task WriteAsync(string path, bool second)
    {
        const int two = 2;
        const int twenty = 20;
        const int twentyTwo = 22;
        object?[][] values = second
            ? [[two, GroupSize], [GroupSize, 1], [null, null], [twenty, 1], [twentyTwo, null], [null, null]]
            : [[1, two], [GroupSize, two], [null, null], [twenty, two], [twentyTwo, null], [null, null]];
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        foreach (var value in values)
        {
            rows.Add(new Dictionary<string, object?> { ["x"] = value[0], ["y"] = value[1] });
        }

        var schema = new Dictionary<string, Type> { ["x"] = typeof(int), ["y"] = typeof(int) };
        await using var stream = File.Create(path);
        var options = new ParquetWriteOptions { RowGroupSize = GroupSize, BloomFilterBytes = BloomBytes };
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, options, CancellationToken.None);
    }
}
