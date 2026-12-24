// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Checks Bloom reads retain cancellation, I/O failures and caller stream ownership.</summary>
public sealed class ParquetBloomCancellationTests
{
    /// <summary>Split-block filter width.</summary>
    private const int BlockBytes = 32;

    /// <summary>Filter-read cancellation propagates while preserving a reusable caller-owned source.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancellationDuringFilterAccessLeavesSourceReusableAsync()
    {
        using var cancellation = new CancellationTokenSource();
        await using var source = new ObservedStream(Fixture(), () => cancellation.Cancel());
        var sequence = source.QueryBloomProbeAsync(
            "SELECT might_contain FROM parquet_bloom_probe('input')",
            ["x"],
            [],
            cancellation.Token);
        await Assert.That(async () => await sequence.ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(source.CanRead).IsTrue();
        source.OnFilter = null;
        var replay = source.QueryBloomProbeAsync(
            "SELECT might_contain FROM parquet_bloom_probe('input')",
            ["x"],
            [],
            CancellationToken.None);
        var first = await replay.SingleAsync();
        var second = await replay.SingleAsync();
        await Assert.That(first["might_contain"] is false).IsTrue();
        await Assert.That(second["might_contain"] is false).IsTrue();
    }

    /// <summary>A genuine stream failure cannot be treated as optional missing Bloom metadata.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FilterIoFailurePropagatesWithoutClosingSourceAsync()
    {
        var failure = new IOException("injected filter read failure");
        await using var source = new ObservedStream(Fixture(), () => throw failure);
        var actual = await Assert.That(async () =>
            await Parquet.ProbeBloomFiltersAsync(source, ["x"], [], CancellationToken.None)).Throws<IOException>();
        await Assert.That(actual).IsSameReferenceAs(failure);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Constructs independent footer metadata pointing at one empty Bloom filter.</summary>
    /// <returns>Complete file bytes.</returns>
    private static byte[] Fixture()
    {
        using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(Convert.FromHexString("15401C1C00001C1C00001C1C000000"));
        stream.Write(new byte[BlockBytes]);
        var footer = Convert.FromHexString("491C191C3C39180178B608155E00000000");
        stream.Write(footer);
        Span<byte> length = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        return stream.ToArray();
    }

    /// <summary>Observes reads targeting the optional filter while preserving normal seek behavior.</summary>
    /// <param name="bytes">Independent file bytes.</param>
    /// <param name="onFilter">Read observer.</param>
    private sealed class ObservedStream(byte[] bytes, Action onFilter) : MemoryStream(bytes)
    {
        /// <summary>Beginning of the independently encoded filter.</summary>
        private const int FilterStart = 4;

        /// <summary>First byte after filter header and bitset.</summary>
        private const int FilterEnd = 51;

        /// <summary>Gets or sets the optional filter read observer.</summary>
        public Action? OnFilter { get; set; } = onFilter;

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Observe();
            cancellationToken.ThrowIfCancellationRequested();
            return base.ReadAsync(buffer, cancellationToken);
        }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            Observe();
            return base.Read(buffer, offset, count);
        }

        /// <inheritdoc/>
        public override int ReadByte()
        {
            Observe();
            return base.ReadByte();
        }

        /// <summary>Runs the observer only for reads beginning inside the filter.</summary>
        private void Observe()
        {
            if (Position >= FilterStart && Position < FilterEnd)
            {
                OnFilter?.Invoke();
            }
        }
    }
}
