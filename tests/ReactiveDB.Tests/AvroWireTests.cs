// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Independently checks the Avro object container wire format.</summary>
public sealed class AvroWireTests
{
    /// <summary>Magic Length.</summary>
    private const int MagicLength = 4;

    /// <summary>Sync Length.</summary>
    private const int SyncLength = 16;

    /// <summary>Pair Count.</summary>
    private const int PairCount = 2;

    /// <summary>Payload Length.</summary>
    private const int PayloadLength = 7;

    /// <summary>Continuation Bit.</summary>
    private const int ContinuationBit = 128;

    /// <summary>Value Mask.</summary>
    private const int ValueMask = 127;

    /// <summary>Exercises every container boundary through asynchronous single-byte reads.</summary>
    /// <param name="deflate">Whether to compress payloads.</param>
    /// <returns>Completion of the round trip.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReadsFragmentedContainer(bool deflate)
    {
        const string schema = """{"type":"record","name":"Row","fields":[{"name":"id","type":"int"},{"name":"text","type":"string"}]}""";
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, schema, Rows(), deflate, PairCount, CancellationToken.None);
        await using var input = new AsyncOnlySource(output.ToArray());
        var rows = await AvroFile.ReadAsync(input, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(PairCount + 1);
        await Assert.That(rows[1]["text"]).IsEqualTo("bc");
        await Assert.That(input.CanRead).IsTrue();
    }

    /// <summary>Checks literal payload bytes, block counts, and repeated synchronization markers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UncompressedBlocksHaveKnownPayloadAndSynchronization()
    {
        const string schema = "{\"type\":\"record\",\"name\":\"Row\",\"fields\":[{\"name\":\"id\",\"type\":\"int\"},{\"name\":\"text\",\"type\":\"string\"}]}";
        await using var destination = new AsyncOnlyDestination();
        await AvroFile.WriteAsync(destination, schema, Rows(), deflate: false, recordsPerBlock: PairCount, cancellationToken: CancellationToken.None);
        var bytes = destination.ToArray();
        await Assert.That(Convert.ToHexString(bytes.AsSpan(0, MagicLength))).IsEqualTo("4F626A01");
        var offset = MagicLength;
        var entries = ReadLong(bytes, ref offset);
        while (entries != 0)
        {
            if (entries < 0)
            {
                entries = -entries;
                _ = ReadLong(bytes, ref offset);
            }

            for (long index = 0; index < entries; index++)
            {
                var keyLength = checked((int)ReadLong(bytes, ref offset));
                offset += keyLength;
                var valueLength = checked((int)ReadLong(bytes, ref offset));
                offset += valueLength;
            }

            entries = ReadLong(bytes, ref offset);
        }

        var sync = Convert.ToHexString(bytes.AsSpan(offset, SyncLength));
        offset += SyncLength;
        await Assert.That(ReadLong(bytes, ref offset)).IsEqualTo((long)PairCount);
        await Assert.That(ReadLong(bytes, ref offset)).IsEqualTo((long)PayloadLength);
        await Assert.That(Convert.ToHexString(bytes.AsSpan(offset, PayloadLength))).IsEqualTo("02026101046263");
        offset += PayloadLength;
        await Assert.That(Convert.ToHexString(bytes.AsSpan(offset, SyncLength))).IsEqualTo(sync);
        offset += SyncLength;
        await Assert.That(ReadLong(bytes, ref offset)).IsEqualTo(1L);
        await Assert.That(ReadLong(bytes, ref offset)).IsEqualTo((long)PairCount);
        await Assert.That(Convert.ToHexString(bytes.AsSpan(offset, PairCount))).IsEqualTo("0000");
        offset += PairCount;
        await Assert.That(Convert.ToHexString(bytes.AsSpan(offset, SyncLength))).IsEqualTo(sync);
        offset += SyncLength;
        await Assert.That(offset).IsEqualTo(bytes.Length);
    }

    /// <summary>Supplies records with independently calculable binary encodings.</summary>
    /// <returns>The input records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["id"] = 1, ["text"] = "a" };
        yield return new Dictionary<string, object?> { ["id"] = -1, ["text"] = "bc" };
        yield return new Dictionary<string, object?> { ["id"] = 0, ["text"] = string.Empty };
    }

    /// <summary>Reads an independent zigzag variable length integer.</summary>
    /// <param name="bytes">Container bytes.</param>
    /// <param name="offset">The current position.</param>
    /// <returns>The signed value.</returns>
    private static long ReadLong(byte[] bytes, ref int offset)
    {
        ulong value = 0;
        var shift = 0;
        byte part;
        do
        {
            part = bytes[offset];
            offset++;
            value |= (ulong)(part & ValueMask) << shift;
            shift += PayloadLength;
        }
        while ((part & ContinuationBit) != 0);
        return (long)(value >> 1) ^ -((long)value & 1);
    }

    /// <summary>A fragmented source that only permits asynchronous reads.</summary>
    /// <param name="data">Encoded container.</param>
    private sealed class AsyncOnlySource(byte[] data) : MemoryStream(data, false)
    {
        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override int Read(Span<byte> buffer) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override int ReadByte() => throw new NotSupportedException();

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (buffer.IsEmpty || Position == Length)
            {
                return ValueTask.FromResult(0);
            }

            buffer.Span[0] = (byte)base.ReadByte();
            return ValueTask.FromResult(1);
        }
    }

    /// <summary>A destination that rejects synchronous writes.</summary>
    private sealed class AsyncOnlyDestination : MemoryStream
    {
        /// <summary>Unexpected synchronous write.</summary>
        private const string SyncError = "Synchronous write.";

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new InvalidOperationException(SyncError);

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer) => throw new InvalidOperationException(SyncError);

        /// <inheritdoc/>
        public override void WriteByte(byte value) => throw new InvalidOperationException(SyncError);

        /// <inheritdoc/>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = buffer.ToArray();
            base.Write(bytes, 0, bytes.Length);
            return ValueTask.CompletedTask;
        }

        /// <inheritdoc/>
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            base.Write(buffer, offset, count);
            return Task.CompletedTask;
        }
    }
}
