// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks compressed ORC output on forward-only streams and cancellation during output.</summary>
public sealed class OrcCompressedStreamTests
{
    /// <summary>Uncompressed chunk size chosen to cross several compression blocks.</summary>
    private const int BlockSize = 1024;

    /// <summary>Length of the long text value.</summary>
    private const int TextLength = 4096;

    /// <summary>Each row is written as a separate stripe.</summary>
    private const int StripeRows = 1;

    /// <summary>Expected row and stripe count.</summary>
    private const int RowCount = 3;

    /// <summary>Length of the ORC magic header.</summary>
    private const int HeaderBytes = 3;

    /// <summary>Schema field name.</summary>
    private const string ColumnName = "value";

    /// <summary>Schema used by both tests.</summary>
    private static readonly OrcColumn[] Columns = [new(ColumnName, OrcColumnKind.String)];

    /// <summary>Each compressed codec writes readable multi-stripe output without seeking or synchronous writes.</summary>
    /// <param name="compression">Requested codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcCompression.Zlib)]
    [Arguments(OrcCompression.Snappy)]
    [Arguments(OrcCompression.Lzo)]
    [Arguments(OrcCompression.Lz4)]
    [Arguments(OrcCompression.Zstandard)]
    public async Task ForwardOnlyRoundTrip(OrcCompression compression)
    {
        var text = new string('a', TextLength);
        object?[][] input = [[text], ["é😀"], [null]];
        await using var output = new ForwardOutput();
        await OrcFile.WriteAsync(output, Columns, input.ToAsyncEnumerable(), Options(compression), CancellationToken.None);
        await Assert.That(output.CanWrite).IsTrue();
        var bytes = output.Snapshot();
        var metadata = OrcFile.ReadMetadata(bytes);
        await Assert.That(metadata.RowCount).IsEqualTo((ulong)RowCount);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(RowCount);
        await using var source = new MemoryStream(bytes);
        var rows = await OrcFile.ReadAsync(source, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][ColumnName]).IsEqualTo(text);
        await Assert.That(rows[1][ColumnName]).IsEqualTo("é😀");
        await Assert.That(rows[StripeRows + 1][ColumnName]).IsNull();
    }

    /// <summary>Cancellation after output begins stops writing, disposes the source and leaves the destination open.</summary>
    /// <param name="compression">Requested codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcCompression.Zlib)]
    [Arguments(OrcCompression.Snappy)]
    [Arguments(OrcCompression.Lzo)]
    [Arguments(OrcCompression.Lz4)]
    [Arguments(OrcCompression.Zstandard)]
    public async Task CancellationDuringOutput(OrcCompression compression)
    {
        using var cancellation = new CancellationTokenSource();
        await using var output = new ForwardOutput(cancellation);
        var producer = new Producer();
        await Assert.That(async () => await OrcFile.WriteAsync(output, Columns, producer.Rows(), Options(compression), cancellation.Token))
            .Throws<OperationCanceledException>();
        await Assert.That(cancellation.IsCancellationRequested).IsTrue();
        await Assert.That(output.Snapshot().Length > HeaderBytes).IsTrue();
        await Assert.That(output.CanWrite).IsTrue();
        await Assert.That(producer.Disposed).IsTrue();
    }

    /// <summary>Creates bounded compression settings.</summary>
    /// <param name="compression">Requested codec.</param>
    /// <returns>Writer options.</returns>
    private static OrcWriteOptions Options(OrcCompression compression) => new() { Compression = compression, BlockSize = BlockSize, StripeRows = StripeRows };

    /// <summary>Tracks cleanup of a source suspended while its first stripe is written.</summary>
    private sealed class Producer
    {
        /// <summary>Gets a value indicating that the enumerator has been disposed.</summary>
        internal bool Disposed { get; private set; }

        /// <summary>Yields data requiring multiple compressed blocks.</summary>
        /// <returns>Rows for the writer.</returns>
        internal async IAsyncEnumerable<object?[]> Rows()
        {
            await Task.CompletedTask;
            try
            {
                yield return [new string('z', TextLength)];
                yield return ["later"];
            }
            finally
            {
                Disposed = true;
            }
        }
    }

    /// <summary>Captures asynchronous forward writes and can cancel after a payload write.</summary>
    /// <param name="cancellation">Optional cancellation source.</param>
    private sealed class ForwardOutput(CancellationTokenSource? cancellation = null) : Stream
    {
        /// <summary>Trigger cancellation after the header and first payload write.</summary>
        private const int CancelAfterWrites = 2;

        /// <summary>Captured output bytes.</summary>
        private readonly MemoryStream _buffer = new();

        /// <summary>Number of nonempty writes.</summary>
        private int _writes;

        /// <inheritdoc/>
        public override bool CanRead => false;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => _buffer.CanWrite;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc/>
        public override void Flush() => throw new NotSupportedException();

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await _buffer.WriteAsync(buffer, cancellationToken);
            if (buffer.IsEmpty)
            {
                return;
            }

            _writes++;
            if (_writes != CancelAfterWrites || cancellation is null)
            {
                return;
            }

            await cancellation.CancelAsync();
        }

        /// <summary>Copies all bytes written so far.</summary>
        /// <returns>Output snapshot.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal byte[] Snapshot() => _buffer.ToArray();

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _buffer.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
