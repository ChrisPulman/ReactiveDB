// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks optional Bloom corruption fails explicit probes but retains matching SQL rows.</summary>
public sealed class ParquetBloomCorruptionTests
{
    /// <summary>Minimum split block size.</summary>
    private const int BloomBytes = 32;

    /// <summary>Upper row group bound.</summary>
    private const int LastValue = 3;

    /// <summary>Standard serialized single-block header.</summary>
    private static readonly byte[] Header = Convert.FromHexString("15401C1C00001C1C00001C1C000000");

    /// <summary>Mutated generated headers exercise explicit failures and conservative optional pruning.</summary>
    /// <param name="scenario">Corruption selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task InvalidHeaderRetainsMatchingRowsAsync(int scenario)
    {
        var bytes = await CreateAsync();
        var offset = bytes.AsSpan().IndexOf(Header);
        await Assert.That(offset >= 0).IsTrue();
        const int algorithm = 3;
        const byte invalidSize = 4;
        const byte oversized = 126;
        bytes[offset + (scenario == 1 ? algorithm : 1)] = scenario switch { 0 => invalidSize, 1 => 0, _ => oversized };

        await using var corrupted = new MemoryStream(bytes);
        byte[] physical = [1, 0, 0, 0];
        await Assert.That(async () => await Parquet.ProbeBloomFiltersAsync(
            corrupted,
            ["x"],
            physical,
            CancellationToken.None)).Throws<FormatException>();
        const string sql = "SELECT x FROM read_parquet('input') WHERE x = 1";
        var found = await corrupted.QueryParquetAsync(sql, CancellationToken.None).SingleAsync();
        await Assert.That(found["x"]).IsEqualTo(1);
        const string absent = "SELECT x FROM read_parquet('input') WHERE x = 2";
        var missing = await corrupted.QueryParquetAsync(absent, CancellationToken.None).ToArrayAsync();
        await Assert.That(missing.Length).IsEqualTo(0);
        await Assert.That(corrupted.CanRead).IsTrue();
    }

    /// <summary>Only optional truncation falls back to decoding the original rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BlockReadFailuresAsync()
    {
        var image = await CreateAsync();
        var block = image.AsSpan().IndexOf(Header) + Header.Length;
        const string sql = "SELECT x FROM read_parquet('input') WHERE x = 1";
        await using var truncated = new FailingStream(image, block, new EndOfStreamException());
        var rows = await truncated.QueryParquetAsync(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(truncated.Triggered).IsTrue();
        var error = new IOException("Read failed.");
        await using var broken = new FailingStream(image, block, error);
        var thrown = await Assert.That(async () => await broken.QueryParquetAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<IOException>();
        await Assert.That(thrown).IsSameReferenceAs(error);
        await using var canceled = new FailingStream(image, block, new OperationCanceledException());
        await Assert.That(async () => await canceled.QueryParquetAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Writes one block and one integer page.</summary>
    /// <returns>Parquet image.</returns>
    private static async Task<byte[]> CreateAsync()
    {
        await using var original = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] rows =
        [
            new Dictionary<string, object?> { ["x"] = 1 },
            new Dictionary<string, object?> { ["x"] = LastValue },
        ];
        var schema = new Dictionary<string, Type> { ["x"] = typeof(int) };
        var options = new ParquetWriteOptions { BloomFilterBytes = BloomBytes };
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, original, options, CancellationToken.None);
        return original.ToArray();
    }

    /// <summary>Injects a failure at the first byte of the Bloom bitset.</summary>
    /// <param name="image">Original file.</param>
    /// <param name="offset">Bitset start.</param>
    /// <param name="error">Injected error.</param>
    private sealed class FailingStream(byte[] image, long offset, Exception error) : MemoryStream(image)
    {
        /// <summary>Gets a value indicating whether the block read was attempted.</summary>
        internal bool Triggered { get; private set; }

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position == offset)
            {
                Triggered = true;
                return ValueTask.FromException<int>(error);
            }

            return base.ReadAsync(buffer, cancellationToken);
        }
    }
}
