// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks selective Bloom probing through measured physical stream reads.</summary>
public sealed class ParquetBloomIoTests
{
    /// <summary>Large filter whose full payload must not be fetched for one probe.</summary>
    private const int FilterBytes = 1_048_576;

    /// <summary>One substantial data page and row group.</summary>
    private const int RowCount = 4096;

    /// <summary>Skips absent in-range values using selective blocks and avoids probing disjoint statistics.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LargeFilterProbesSkipPagesAndDeduplicateCandidates()
    {
        var image = await CreateAsync();
        var probe = await ReadAsync(image, "x = 123", true);
        var unpruned = await ReadAsync(image, "x = 123", false);
        var repeated = await ReadAsync(image, "x IN (123,123,123)", true);
        var disjoint = await ReadAsync(image, "x = -1", true);
        await Assert.That(probe.Rows).IsEqualTo(0);
        await Assert.That(unpruned.Rows).IsEqualTo(0);
        await Assert.That(repeated.Rows).IsEqualTo(0);
        await Assert.That(disjoint.Rows).IsEqualTo(0);
        await Assert.That(probe.Bytes).IsLessThan(unpruned.Bytes);
        await Assert.That(probe.Bytes).IsLessThan((long)FilterBytes);
        await Assert.That(repeated.Bytes).IsLessThanOrEqualTo(probe.Bytes);
        await Assert.That(disjoint.Bytes).IsLessThan(probe.Bytes);
    }

    /// <summary>Counts bytes for one independent SQL scan.</summary>
    /// <param name="image">Parquet file bytes.</param>
    /// <param name="predicate">Integer predicate.</param>
    /// <param name="bloom">Whether Bloom pruning is enabled.</param>
    /// <returns>Rows and physical bytes read.</returns>
    private static async Task<(int Rows, long Bytes)> ReadAsync(byte[] image, string predicate, bool bloom)
    {
        await using var stream = new CountedStream(image);
        var options = new ParquetScanOptions { EnableBloomFilterPruning = bloom };
        var rows = await stream.QueryParquetAsync($"SELECT x FROM read_parquet('input') WHERE {predicate}", null, options, CancellationToken.None).ToArrayAsync();
        return (rows.Length, stream.Bytes);
    }

    /// <summary>Writes even integer values with a wide min/max range and a large Bloom filter.</summary>
    /// <returns>Complete file image.</returns>
    private static async Task<byte[]> CreateAsync()
    {
        var rows = new IReadOnlyDictionary<string, object?>[RowCount];
        const int step = 2;
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { ["x"] = index * step };
        }

        await using var stream = new MemoryStream();
        var schema = new Dictionary<string, Type> { ["x"] = typeof(int) };
        var options = new ParquetWriteOptions { RowGroupSize = RowCount, BloomFilterBytes = FilterBytes };
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, options, CancellationToken.None);
        return stream.ToArray();
    }

    /// <summary>Measures physical asynchronous reads without interpreting file layout.</summary>
    /// <param name="image">File bytes.</param>
    private sealed class CountedStream(byte[] image) : MemoryStream(image)
    {
        /// <summary>Gets bytes actually supplied to the reader.</summary>
        internal long Bytes { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var count = await base.ReadAsync(buffer, cancellationToken);
            Bytes += count;
            return count;
        }
    }
}
