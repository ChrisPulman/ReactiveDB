// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Owned, backpressured managed IPC export.</summary>
public static partial class ArrowIpc
{
    /// <summary>Exports independent IPC streams. Dispose every handle before requesting another batch.</summary>
    /// <param name="batch">Source window, which must remain unchanged during export.</param>
    /// <param name="maxRows">Maximum rows per stream, also capped at 4096.</param>
    /// <param name="maxBytes">Maximum encoded bytes per stream including framing, excluding pool slack and scratch space.</param>
    /// <param name="pool">Caller-owned pool used to rent each output.</param>
    /// <param name="cancellationToken">Cancels encoding and waits for outstanding consumers.</param>
    /// <returns>Consumer-owned streams which remain valid after enumeration ends.</returns>
    /// <exception cref="ArgumentNullException">The batch or pool is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not positive.</exception>
    /// <exception cref="InvalidDataException">The framing or next row cannot fit in the byte limit or pool.</exception>
    public static IAsyncEnumerable<ArrowExportBatch> ExportBatchesAsync(
        ArrowManagedBatch batch,
        int maxRows,
        int maxBytes,
        MemoryPool<byte> pool,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        return ExportWindowsAsync(batch, Math.Min(maxRows, WriteBatchRows), Math.Min(maxBytes, pool.MaxBufferSize), pool, cancellationToken);
    }

    /// <summary>Transfers each lease before waiting for the last consumer to release it.</summary>
    /// <param name="source">Source window.</param>
    /// <param name="rows">Row ceiling.</param>
    /// <param name="bytes">Encoded byte ceiling.</param>
    /// <param name="pool">Output pool.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>One independent stream per window.</returns>
    private static async IAsyncEnumerable<ArrowExportBatch> ExportWindowsAsync(
        ArrowManagedBatch source,
        int rows,
        int bytes,
        MemoryPool<byte> pool,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var encoder = new WindowEncoder(source);
        var start = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lease = encoder.Encode(start, Math.Min(rows, source.Length - start), bytes, pool, cancellationToken);
            start += lease.RowCount;
            yield return lease;
            if (start == source.Length)
            {
                yield break;
            }

            await lease.Released.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Tracks aligned validity, offsets and payload sizes for a growing column.</summary>
    private struct ColumnSize
    {
        /// <summary>Variable-width payload bytes.</summary>
        private long _payload;

        /// <summary>Whether the validity bitmap must be emitted.</summary>
        private bool _nullable;

        /// <summary>Accounts for one more cell.</summary>
        /// <param name="field">Field layout, including offset and fixed binary widths.</param>
        /// <param name="rows">Current number of rows.</param>
        /// <param name="value">Last value.</param>
        /// <returns>Aligned byte count for this column.</returns>
        internal long Append(in ArrowIpcField field, int rows, object? value)
        {
            if (field.IsNullType)
            {
                return 0;
            }

            _nullable |= value is null;
            var bitmap = AlignBytes((rows + BitsPerByte - 1) / BitsPerByte);
            var validity = _nullable ? bitmap : 0;
            if (field.FixedBinaryWidth is int fixedBinaryWidth)
            {
                return validity + AlignBytes((long)rows * fixedBinaryWidth);
            }

            var width = field.ByteWidth;
            if (field.IsView || width < 0)
            {
                return validity + AppendVariable(field, rows, value);
            }

            return validity + (width == 0 ? bitmap : AlignBytes((long)rows * width));
        }

        /// <summary>Rounds a buffer to the next IPC boundary.</summary>
        /// <param name="bytes">Unpadded bytes.</param>
        /// <returns>Aligned bytes.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static long AlignBytes(long bytes) => (bytes + Alignment - 1) & -Alignment;

        /// <summary>Accounts for variable-width descriptors and external payload bytes.</summary>
        /// <param name="field">Variable-width field layout.</param>
        /// <param name="rows">Current number of rows.</param>
        /// <param name="value">Last value.</param>
        /// <returns>Aligned descriptor and payload byte count.</returns>
        private long AppendVariable(in ArrowIpcField field, int rows, object? value)
        {
            var payload = value switch
            {
                byte[] binary => binary.Length,
                string text => Encoding.UTF8.GetByteCount(text),
                _ => 0,
            };
            if (field.IsView)
            {
                if (payload > InlineViewBytes)
                {
                    _payload += payload;
                }

                return AlignBytes((long)rows * ViewSize) + AlignBytes(_payload);
            }

            _payload += payload;
            return AlignBytes(((long)rows + 1) * (field.LargeOffsets ? sizeof(long) : OffsetWidth)) + AlignBytes(_payload);
        }
    }

    /// <summary>Reuses schema metadata and column sizing state for a single enumeration.</summary>
    private sealed class WindowEncoder
    {
        /// <summary>Decoded input.</summary>
        private readonly ArrowManagedBatch _source;

        /// <summary>Resolved writer types.</summary>
        private readonly KeyValuePair<string, Type>[] _columns;

        /// <summary>Reusable IPC schema message.</summary>
        private readonly byte[] _schema;

        /// <summary>Fixed framing cost for the schema.</summary>
        private readonly int _overhead;

        /// <summary>Per-column size state.</summary>
        private readonly ColumnSize[] _sizes;

        /// <summary>Reusable node descriptors.</summary>
        private readonly long[] _nodes;

        /// <summary>Reusable buffer descriptors.</summary>
        private readonly List<long> _buffers;

        /// <summary>Number of variadic payload buffers for view fields.</summary>
        private readonly int _viewCount;

        /// <summary>Initializes a new instance of the <see cref="WindowEncoder"/> class.</summary>
        /// <param name="source">Input window.</param>
        /// <exception cref="NotSupportedException">The batch contains nested fields.</exception>
        internal WindowEncoder(ArrowManagedBatch source)
        {
            _source = source;
            foreach (var field in source.Fields)
            {
                if (field.Nested is not null)
                {
                    throw new NotSupportedException("Nested fields require the managed batch stream or file writer.");
                }
            }

            _columns = ExportColumns(source);
            _schema = WriteMessage(SchemaHeader, WriteSchema(_columns, PlainExportFields(source.Fields)), 0);
            _sizes = new ColumnSize[source.ColumnCount];
            _nodes = new long[source.ColumnCount * PairWords];
            var words = 0;
            foreach (var field in source.Fields)
            {
                words += field.IsNullType ? 0 : ((field with { DictionaryId = null }).BufferCount + (field.IsView ? 1 : 0)) * PairWords;
                if (field.IsView)
                {
                    _viewCount++;
                }
            }

            _buffers = [];
            _ = _buffers.EnsureCapacity(words);
            _overhead = _schema.Length + RecordFrame(0, _nodes, new long[words], 0, viewCount: _viewCount).Length + EndMarker.Length;
        }

        /// <summary>Encodes only the largest prefix that fits both limits.</summary>
        /// <param name="start">Relative input position.</param>
        /// <param name="limit">Available rows.</param>
        /// <param name="budget">Encoded byte ceiling.</param>
        /// <param name="pool">Output pool.</param>
        /// <param name="token">Export cancellation.</param>
        /// <returns>A newly owned stream.</returns>
        internal ArrowExportBatch Encode(int start, int limit, int budget, MemoryPool<byte> pool, CancellationToken token)
        {
            var count = Measure(start, limit, budget, token, out var size);
            using var body = new MemoryStream(size);
            _buffers.Clear();
            for (var index = 0; index < _columns.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                _nodes[index * PairWords] = count;
                _nodes[(index * PairWords) + 1] = WriteColumn(_source.Window(index, start, count), _columns[index].Value, body, _buffers, _source.Fields[index]);
            }

            var frame = RecordFrame(count, _nodes, [.. _buffers], body.Length, viewCount: _viewCount);
            var length = _overhead + size;
            var owner = pool.Rent(length);
            try
            {
                token.ThrowIfCancellationRequested();
                var target = owner.Memory.Span[..length];
                _schema.CopyTo(target);
                frame.CopyTo(target[_schema.Length..]);
                body.GetBuffer().AsSpan(0, size).CopyTo(target[(_schema.Length + frame.Length)..]);
                EndMarker.CopyTo(target[^EndMarker.Length..]);
                return new(owner, length, count);
            }
            catch
            {
                owner.Dispose();
                throw;
            }
        }

        /// <summary>Accumulates aligned sizes without materializing any oversized row.</summary>
        /// <param name="start">First input row.</param>
        /// <param name="limit">Maximum row count.</param>
        /// <param name="budget">Stream size ceiling.</param>
        /// <param name="token">Export cancellation.</param>
        /// <param name="size">Selected body size.</param>
        /// <returns>Number of rows selected.</returns>
        /// <exception cref="InvalidDataException">No valid stream fits.</exception>
        private int Measure(int start, int limit, int budget, CancellationToken token, out int size)
        {
            Array.Clear(_sizes);
            size = 0;
            var count = 0;
            do
            {
                token.ThrowIfCancellationRequested();
                var rows = limit == 0 ? 0 : count + 1;
                long length = 0;
                for (var index = 0; index < _sizes.Length; index++)
                {
                    var value = rows == 0 ? null : _source.Window(index, start + count, 1)[0];
                    length += _sizes[index].Append(_source.Fields[index], rows, value);
                }

                if (length + _overhead > budget)
                {
                    if (count == 0)
                    {
                        throw new InvalidDataException("The Arrow IPC byte budget cannot accommodate the next record.");
                    }

                    break;
                }

                size = (int)length;
                count = rows;
            }
            while (count < limit);

            return count;
        }
    }
}
