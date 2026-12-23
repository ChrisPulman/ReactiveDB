// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks forward-only ORC output, stripe timing and captured declarations.</summary>
public sealed class OrcExportStreamingTests
{
    /// <summary>Field name used in the test schema.</summary>
    private const string ColumnName = "value";

    /// <summary>ORC header byte count.</summary>
    private const int HeaderBytes = 3;

    /// <summary>Expected stripe and row count.</summary>
    private const int RowCount = 2;

    /// <summary>Full stripes are written before requesting the next row, and caller schema mutation is isolated.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task WritesStripesBeforeAdvancingAndSnapshotsSchema()
    {
        await using var output = new AsyncDestination();
        OrcColumn[] columns = [new(ColumnName, OrcColumnKind.String)];
        await OrcFile.WriteAsync(output, columns, ObservedRows(output, columns), 1, CancellationToken.None);
        var bytes = output.Snapshot();
        var metadata = OrcFile.ReadMetadata(bytes);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(RowCount);
        await using var input = new MemoryStream(bytes);
        var rows = await OrcFile.ReadAsync(input).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][ColumnName]).IsEqualTo("first");
        await Assert.That(rows[1][ColumnName]).IsEqualTo("second");
        await Assert.That(output.CanWrite).IsTrue();
    }

    /// <summary>An empty source still writes a readable schema and zero stripes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyInputWritesReadableMetadata()
    {
        await using var output = new AsyncDestination();
        await OrcFile.WriteAsync(output, [new OrcColumn(ColumnName, OrcColumnKind.String)], AsyncEnumerable.Empty<object?[]>(), 1, CancellationToken.None);
        var bytes = output.Snapshot();
        var metadata = OrcFile.ReadMetadata(bytes);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(0);
        await using var input = new MemoryStream(bytes);
        var rows = await OrcFile.ReadAsync(input).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Mutates caller declarations and observes stripe publication between rows.</summary>
    /// <param name="output">Forward-only output.</param>
    /// <param name="columns">Caller declarations.</param>
    /// <returns>Two rows.</returns>
    private static async IAsyncEnumerable<object?[]> ObservedRows(AsyncDestination output, OrcColumn[] columns)
    {
        columns[0] = new("changed", OrcColumnKind.Int);
        yield return ["first"];
        await Assert.That(output.Snapshot().Length > HeaderBytes).IsTrue();
        yield return ["second"];
    }

    /// <summary>Allows only asynchronous forward writes, retaining bytes for independent reads.</summary>
    private sealed class AsyncDestination : Stream
    {
        /// <summary>Written bytes.</summary>
        private readonly MemoryStream _buffer = new();

        /// <inheritdoc/>
        public override bool CanRead => false;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => true;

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
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            _buffer.WriteAsync(buffer, cancellationToken);

        /// <summary>Copies the bytes written so far.</summary>
        /// <returns>Snapshot of the destination.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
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
