// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks decoded byte limits and compressed stream failures.</summary>
public sealed class TextCompressionBudgetTests
{
    /// <summary>A maximum budget reads normally and rejects a byte beyond the maximum without arithmetic overflow.</summary>
    /// <param name="asynchronous">Whether to use the asynchronous entry point.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MaximumBudget(bool asynchronous)
    {
        await using var stream = new BoundedDecodedStream(new MemoryStream([1, 1]), long.MaxValue);
        var buffer = new byte[1];
        if (asynchronous)
        {
            await Assert.That(await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None)).IsEqualTo(1);
            Consumed(stream) = long.MaxValue - 1;
            await Assert.That(await stream.ReadAsync(Memory<byte>.Empty, CancellationToken.None)).IsEqualTo(0);
            await Assert.That(await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None)).IsEqualTo(1);
            await Assert.That(await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None)).IsEqualTo(0);
        }
        else
        {
            await Assert.That(() => stream.Read(buffer, 0, buffer.Length)).IsEqualTo(1);
            Consumed(stream) = long.MaxValue - 1;
            await Assert.That(() => stream.Read(Span<byte>.Empty)).IsEqualTo(0);
            await Assert.That(() => stream.Read(buffer, 0, buffer.Length)).IsEqualTo(1);
            await Assert.That(() => stream.Read(buffer, 0, buffer.Length)).IsEqualTo(0);
        }

        await using var overflow = new BoundedDecodedStream(new MemoryStream([1]), long.MaxValue);
        Consumed(overflow) = long.MaxValue;
        if (asynchronous)
        {
            await Assert.That(async () => await overflow.ReadAsync(buffer.AsMemory(), CancellationToken.None)).Throws<InvalidDataException>();
        }
        else
        {
            await Assert.That(() => overflow.Read(buffer, 0, buffer.Length)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Zero budget permits EOF and rejects a decoded byte.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ZeroBudget()
    {
        await using var empty = new BoundedDecodedStream(new MemoryStream(), 0);
        var buffer = new byte[1];
        await Assert.That(() => empty.Read(buffer, 0, buffer.Length)).IsEqualTo(0);
        await Assert.That(await empty.ReadAsync(buffer.AsMemory(), CancellationToken.None)).IsEqualTo(0);
        await using var nonempty = new BoundedDecodedStream(new MemoryStream([1]), 0);
        await Assert.That(() => nonempty.Read(buffer, 0, buffer.Length)).Throws<InvalidDataException>();
    }

    /// <summary>Invalid Zstandard frames report invalid data and leave the caller's stream open.</summary>
    /// <param name="asynchronous">Whether to use the asynchronous entry point.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidZstandard(bool asynchronous)
    {
        const int budget = 1024;
        await using var input = new MemoryStream("invalid zstandard frame"u8.ToArray());
        await using (var stream = new BoundedDecodedStream(TextCodec.ZstandardDecoder(input), budget))
        {
            var buffer = new byte[1];
            if (asynchronous)
            {
                var error = await Assert.That(async () => await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None)).Throws<InvalidDataException>();
                await Assert.That(error!.InnerException is ZstdSharp.ZstdException).IsTrue();
            }
            else
            {
                var error = await Assert.That(() => stream.Read(buffer, 0, buffer.Length)).Throws<InvalidDataException>();
                await Assert.That(error!.InnerException is ZstdSharp.ZstdException).IsTrue();
            }
        }

        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Decoder truncation is surfaced as invalid compressed data on both read paths.</summary>
    /// <param name="asynchronous">Whether to use the asynchronous entry point.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TruncatedDecoder(bool asynchronous)
    {
        await using var stream = new BoundedDecodedStream(new TruncatedStream(), 1);
        var buffer = new byte[1];
        if (asynchronous)
        {
            var error = await Assert.That(async () => await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None)).Throws<InvalidDataException>();
            await Assert.That(error!.InnerException is EndOfStreamException).IsTrue();
        }
        else
        {
            var error = await Assert.That(() => stream.Read(buffer, 0, buffer.Length)).Throws<InvalidDataException>();
            await Assert.That(error!.InnerException is EndOfStreamException).IsTrue();
        }
    }

    /// <summary>Accesses the cumulative count to exercise the otherwise unreachable long boundary.</summary>
    /// <param name="stream">Bounded stream.</param>
    /// <returns>Reference to its consumed byte count.</returns>
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_read")]
    private static extern ref long Consumed(BoundedDecodedStream stream);

    /// <summary>Decoder stand-in that signals a truncated compressed frame.</summary>
    private sealed class TruncatedStream : MemoryStream
    {
        /// <inheritdoc/>
        public override int Read(Span<byte> buffer) => throw new EndOfStreamException();

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(new EndOfStreamException());
    }
}
