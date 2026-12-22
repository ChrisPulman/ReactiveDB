// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed Avro containers on asynchronous forward-only streams.</summary>
public sealed class AvroCodecStreamingTests
{
    /// <summary>The record schema.</summary>
    private const string Schema = """{"type":"record","name":"Row","fields":[{"name":"id","type":"int"},{"name":"text","type":"string"}]}""";

    /// <summary>Records per compressed block.</summary>
    private const int BlockRecords = 2;

    /// <summary>Number of records spanning a full block and a partial block.</summary>
    private const int RowCount = 3;

    /// <summary>Round trips multiple compressed blocks without seeking or synchronous I/O.</summary>
    /// <param name="codec">Container compression codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task ForwardOnlyRoundTrip(AvroCodec codec)
    {
        await using var destination = new AsyncDestination();
        await AvroFile.WriteAsync(destination, Schema, Rows(), codec, BlockRecords, CancellationToken.None);
        await Assert.That(destination.CanWrite).IsTrue();
        await Assert.That(destination.CanSeek).IsFalse();
        await using var source = new FragmentedSource(destination.ToArray());
        var rows = await AvroFile.ReadAsync(source, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        for (var index = 0; index < RowCount; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(index);
            await Assert.That(rows[index]["text"]).IsEqualTo("fragmented compressed payload");
        }

        await Assert.That(source.CanRead).IsTrue();
        await Assert.That(source.CanSeek).IsFalse();
    }

    /// <summary>Produces records for multiple compression blocks.</summary>
    /// <returns>Input records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        for (var index = 0; index < RowCount; index++)
        {
            yield return new Dictionary<string, object?> { ["id"] = index, ["text"] = "fragmented compressed payload" };
        }
    }

    /// <summary>Rejects seeking and synchronous writes.</summary>
    private sealed class AsyncDestination : MemoryStream
    {
        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = buffer.ToArray();
            base.Write(bytes, 0, bytes.Length);
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>Reads one byte at a time asynchronously without seeking.</summary>
    /// <param name="data">Encoded container bytes.</param>
    private sealed class FragmentedSource(byte[] data) : MemoryStream(data, false)
    {
        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();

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
            if (buffer.IsEmpty)
            {
                return ValueTask.FromResult(0);
            }

            var value = base.ReadByte();
            if (value < 0)
            {
                return ValueTask.FromResult(0);
            }

            buffer.Span[0] = (byte)value;
            return ValueTask.FromResult(1);
        }
    }
}
