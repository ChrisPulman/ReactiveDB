// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks codec writer guards, cancellation and stream ownership.</summary>
public sealed class AvroCodecGuardTests
{
    /// <summary>Schema used for the writer fixtures.</summary>
    private const string Schema = """{"type":"record","name":"Row","fields":[{"name":"id","type":"int"}]}""";

    /// <summary>One record per block forces a write before the next record.</summary>
    private const int BlockRecords = 1;

    /// <summary>An unsupported codec value.</summary>
    private const AvroCodec InvalidCodec = (AvroCodec)(-1);

    /// <summary>Positional defaults remain compatible with the Boolean overloads.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PositionalDefaultKeepsUncompressedEncoding()
    {
        await using var first = new MemoryStream();
        await using var second = new MemoryStream();
        await AvroFile.WriteAsync(first, Schema, EmptyRows(), default, CancellationToken.None);
        await AvroFile.WriteAsync(second, Schema, EmptyRows(), default, BlockRecords, CancellationToken.None);
        await Assert.That(first.ToArray().AsSpan().IndexOf("null"u8) >= 0).IsTrue();
        await Assert.That(second.ToArray().AsSpan().IndexOf("null"u8) >= 0).IsTrue();
    }

    /// <summary>Rejects unknown codec values before writing to the destination.</summary>
    /// <param name="explicitBlock">Whether to use the explicit block-size overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InvalidCodecIsRejected(bool explicitBlock)
    {
        await using var stream = new MemoryStream();
        await Assert.That(async () => await WriteAsync(stream, EmptyRows(), InvalidCodec, explicitBlock, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(stream.Length).IsEqualTo(0L);
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Writes a readable empty container and leaves the destination open for every codec.</summary>
    /// <param name="codec">Requested codec.</param>
    /// <param name="explicitBlock">Whether to use the explicit block-size overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroCodec.None, false)]
    [Arguments(AvroCodec.Deflate, false)]
    [Arguments(AvroCodec.Snappy, false)]
    [Arguments(AvroCodec.Zstandard, false)]
    [Arguments(AvroCodec.None, true)]
    [Arguments(AvroCodec.Deflate, true)]
    [Arguments(AvroCodec.Snappy, true)]
    [Arguments(AvroCodec.Zstandard, true)]
    public async Task EmptyContainerLeavesStreamOpen(AvroCodec codec, bool explicitBlock)
    {
        await using var stream = new MemoryStream();
        if (explicitBlock)
        {
            await AvroFile.WriteAsync(stream, Schema, EmptyRows(), codec, BlockRecords, CancellationToken.None);
        }
        else
        {
            await AvroFile.WriteAsync(stream, Schema, EmptyRows(), codec);
        }

        await Assert.That(stream.CanWrite).IsTrue();
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects invalid block capacities before writing.</summary>
    /// <param name="count">Requested record capacity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(1_000_001)]
    public async Task InvalidBlockCapacityIsRejected(int count)
    {
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, Schema, EmptyRows(), AvroCodec.None, count, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(stream.Length).IsEqualTo(0L);
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Observes an already canceled token before writing and preserves stream ownership.</summary>
    /// <param name="explicitBlock">Whether to use the explicit block-size overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PreCanceledTokenDoesNotWrite(bool explicitBlock)
    {
        await using var stream = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await WriteAsync(stream, Rows(), AvroCodec.Snappy, explicitBlock, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(stream.Length).IsEqualTo(0L);
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Stops after cancellation between destination writes and leaves partial output open.</summary>
    /// <param name="explicitBlock">Whether to use the explicit block-size overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationBetweenWritesLeavesStreamOpen(bool explicitBlock)
    {
        using var cancellation = new CancellationTokenSource();
        await using var stream = new CancelAfterWriteStream(cancellation);
        await Assert.That(async () => await WriteAsync(stream, Rows(), AvroCodec.Snappy, explicitBlock, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(stream.Writes).IsEqualTo(1);
        await Assert.That(stream.Length > 0).IsTrue();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Invokes either codec overload.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="rows">Records to write.</param>
    /// <param name="codec">Requested codec.</param>
    /// <param name="explicitBlock">Whether to specify block size.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Write completion.</returns>
    private static Task WriteAsync(Stream stream, IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows, AvroCodec codec, bool explicitBlock, CancellationToken token) =>
        explicitBlock ? AvroFile.WriteAsync(stream, Schema, rows, codec, BlockRecords, token) : AvroFile.WriteAsync(stream, Schema, rows, codec, token);

    /// <summary>Produces no records.</summary>
    /// <returns>Empty record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> EmptyRows()
    {
        await Task.CompletedTask;
        yield break;
    }

    /// <summary>Produces a record for the cancellation fixture.</summary>
    /// <returns>Record sequence.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["id"] = 1 };
    }

    /// <summary>Cancels after the first successful destination write.</summary>
    /// <param name="cancellation">Writer cancellation source.</param>
    private sealed class CancelAfterWriteStream(CancellationTokenSource cancellation) : MemoryStream
    {
        /// <summary>Gets the number of successful writes.</summary>
        public int Writes { get; private set; }

        /// <inheritdoc/>
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Write(buffer.Span);
            Writes++;
            await cancellation.CancelAsync();
        }

        /// <inheritdoc/>
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}
