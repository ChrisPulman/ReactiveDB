// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Reads table records into reusable typed column batches for one execution.</summary>
internal sealed class SqlVectorizedScan : IDisposable
{
    /// <summary>Records per batch.</summary>
    internal const int Capacity = 2048;

    /// <summary>Validity words per batch.</summary>
    private const int Words = Capacity / VectorColumns.BitsPerWord;

    /// <summary>Record offset and stored type of each slot.</summary>
    private readonly (int Offset, SqlVectorizedKind Kind)[] _columns;

    /// <summary>Integer values by slot. Empty for other types.</summary>
    private readonly long[][] _integers;

    /// <summary>Double values by slot. Empty for other types.</summary>
    private readonly double[][] _doubles;

    /// <summary>Nullable text lanes by slot.</summary>
    private readonly string?[][] _texts;

    /// <summary>Non-null row bits by slot.</summary>
    private readonly ulong[][] _validity;

    /// <summary>Prevents a second return of the same column arrays.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="SqlVectorizedScan"/> class.</summary>
    /// <param name="columns">Record offset and stored type of each slot.</param>
    internal SqlVectorizedScan((int Offset, SqlVectorizedKind Kind)[] columns)
    {
        _columns = columns;
        _integers = new long[columns.Length][];
        _doubles = new double[columns.Length][];
        _texts = new string?[columns.Length][];
        _validity = new ulong[columns.Length][];
        for (var slot = 0; slot < columns.Length; slot++)
        {
            var real = columns[slot].Kind == SqlVectorizedKind.Double;
            var text = columns[slot].Kind == SqlVectorizedKind.Text;
            _integers[slot] = real || text ? [] : ArrayPool<long>.Shared.Rent(Capacity);
            _doubles[slot] = real ? ArrayPool<double>.Shared.Rent(Capacity) : [];
            _texts[slot] = text ? ArrayPool<string?>.Shared.Rent(Capacity) : [];
            _validity[slot] = ArrayPool<ulong>.Shared.Rent(Words);
        }
    }

    /// <summary>Gets the number of records in the current batch.</summary>
    internal int Count { get; private set; }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        for (var slot = 0; slot < _columns.Length; slot++)
        {
            ArrayPool<ulong>.Shared.Return(_validity[slot], clearArray: true);
            if (_columns[slot].Kind == SqlVectorizedKind.Double)
            {
                ArrayPool<double>.Shared.Return(_doubles[slot], clearArray: true);
            }
            else if (_columns[slot].Kind == SqlVectorizedKind.Text)
            {
                ArrayPool<string?>.Shared.Return(_texts[slot], clearArray: true);
            }
            else
            {
                ArrayPool<long>.Shared.Return(_integers[slot], clearArray: true);
            }
        }
    }

    /// <summary>Reads the next batch of records.</summary>
    /// <param name="cursor">Record source.</param>
    /// <param name="token">Cancels between records.</param>
    /// <param name="records">Optional buffer retaining records for direct projection.</param>
    /// <param name="maximumRows">Maximum records needed by the remaining page.</param>
    /// <returns>Whether the batch is full, so more records may follow.</returns>
    internal async ValueTask<bool> FillAsync(IAsyncEnumerator<SqlRecord> cursor, CancellationToken token, SqlRecord[]? records = null, int maximumRows = Capacity)
    {
        Reset();
        while (Count < maximumRows && await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            Read(cursor.Current.Values, Count);
            if (records is not null)
            {
                records[Count] = cursor.Current;
            }

            Count++;
        }

        return Count == maximumRows;
    }

    /// <summary>Loads the next bounded batch from an ordered record page.</summary>
    /// <param name="page">Ordered page records.</param>
    /// <param name="start">First record to load, including the end offset for an empty batch.</param>
    /// <exception cref="ArgumentNullException">The page is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The offset is outside the page.</exception>
    internal void LoadPage(SqlRecord[] page, int start)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, page.Length);
        Reset();
        var length = Math.Min(Capacity, page.Length - start);
        while (Count < length)
        {
            Read(page[start + Count].Values, Count);
            Count++;
        }
    }

    /// <summary>Gets an integer slot of the current batch.</summary>
    /// <param name="slot">Integer slot.</param>
    /// <returns>Borrowed flat column.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal VectorColumn<long> Integers(int slot) => VectorColumns.Flat<long>(_integers[slot].AsMemory(0, Count), _validity[slot]);

    /// <summary>Reads a bounded ordering key directly from the selected column.</summary>
    /// <param name="slot">Ordering column.</param>
    /// <param name="row">Physical row.</param>
    /// <returns>Validity and numeric bits. Text keys stay in the retained source row.</returns>
    internal (bool Valid, long Bits) OrderKey(int slot, int row)
    {
        var valid = (_validity[slot][row / VectorColumns.BitsPerWord] & (1UL << (row % VectorColumns.BitsPerWord))) != 0;
        var bits = _columns[slot].Kind switch
        {
            SqlVectorizedKind.Double => BitConverter.DoubleToInt64Bits(_doubles[slot][row]),
            SqlVectorizedKind.Text => 0L,
            _ => _integers[slot][row],
        };
        return (valid, bits);
    }

    /// <summary>Selects matching validity bits without loading column values.</summary>
    /// <param name="slot">Column slot.</param>
    /// <param name="valid">Whether a set bit matches.</param>
    /// <param name="input">Optional ordered candidate rows.</param>
    /// <param name="destination">Selected row indices.</param>
    /// <param name="token">Cancellation between chunks.</param>
    /// <returns>Number of matching rows.</returns>
    internal int FilterValidity(int slot, bool valid, ReadOnlyMemory<int>? input, Span<int> destination, CancellationToken token)
    {
        var mask = _validity[slot];
        var candidates = input.GetValueOrDefault().Span;
        var length = input.HasValue ? candidates.Length : Count;
        var count = 0;
        for (var index = 0; index < length; index++)
        {
            VectorOperators.CheckChunk(index, token);
            var row = input.HasValue ? candidates[index] : index;
            destination[count] = row;
            count += ((mask[row / VectorColumns.BitsPerWord] & (1UL << (row % VectorColumns.BitsPerWord))) != 0) == valid ? 1 : 0;
        }

        return count;
    }

    /// <summary>Gets a double slot of the current batch.</summary>
    /// <param name="slot">Double slot.</param>
    /// <returns>Borrowed flat column.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal VectorColumn<double> Doubles(int slot) => VectorColumns.Flat<double>(_doubles[slot].AsMemory(0, Count), _validity[slot]);

    /// <summary>Gets nullable text lanes of the current batch.</summary>
    /// <param name="slot">Text slot.</param>
    /// <returns>Borrowed text lanes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<string?> Texts(int slot) => _texts[slot].AsSpan(0, Count);

    /// <summary>Copies selected computed lanes into a nullable numeric aggregate slot.</summary>
    /// <param name="batch">Evaluated computed expressions.</param>
    /// <param name="step">Computed instruction index.</param>
    /// <param name="destination">Dedicated destination slot.</param>
    /// <param name="selection">Selected physical positions, or null for every row.</param>
    /// <param name="token">Cancellation between chunks.</param>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    /// <exception cref="OverflowException">A selected expression overflowed.</exception>
    internal void Materialize(SqlComputedBatch batch, int step, int destination, ReadOnlyMemory<int>? selection, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var validity = _validity[destination];
        Array.Clear(validity);
        var selected = selection.GetValueOrDefault().Span;
        var length = selection.HasValue ? selected.Length : Count;
        var real = _columns[destination].Kind == SqlVectorizedKind.Double;
        for (var index = 0; index < length; index++)
        {
            VectorOperators.CheckChunk(index, token);
            var row = selection.HasValue ? selected[index] : index;
            var (valid, bits) = batch.OrderKey(step, row);
            if (!valid)
            {
                continue;
            }

            validity[row / VectorColumns.BitsPerWord] |= 1UL << (row % VectorColumns.BitsPerWord);
            if (real)
            {
                _doubles[destination][row] = BitConverter.Int64BitsToDouble(bits);
            }
            else
            {
                _integers[destination][row] = bits;
            }
        }
    }

    /// <summary>Copies selected source lanes into a separate nullable aggregate slot.</summary>
    /// <param name="source">Source slot, or minus one for a COUNT(*) constant.</param>
    /// <param name="destination">Dedicated destination slot with no stored record offset.</param>
    /// <param name="selected">Selected physical row indices.</param>
    /// <param name="token">Cancellation between chunks.</param>
    internal void Mask(int source, int destination, ReadOnlySpan<int> selected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var validity = _validity[destination];
        Array.Clear(validity);
        Array.Clear(_texts[destination]);
        for (var index = 0; index < selected.Length; index++)
        {
            VectorOperators.CheckChunk(index, token);
            var row = selected[index];
            var word = row / VectorColumns.BitsPerWord;
            var bit = 1UL << (row % VectorColumns.BitsPerWord);
            if (source >= 0 && (_validity[source][word] & bit) == 0)
            {
                continue;
            }

            validity[word] |= bit;
            if (source < 0)
            {
                _integers[destination][row] = 1;
            }
            else
            {
                CopyLane(source, destination, row);
            }
        }
    }

    /// <summary>Copies a valid lane between slots of the same storage kind.</summary>
    /// <param name="source">Source slot.</param>
    /// <param name="destination">Destination slot.</param>
    /// <param name="row">Physical row index.</param>
    private void CopyLane(int source, int destination, int row)
    {
        switch (_columns[source].Kind)
        {
            case SqlVectorizedKind.Double:
            {
                _doubles[destination][row] = _doubles[source][row];
                break;
            }

            case SqlVectorizedKind.Text:
            {
                _texts[destination][row] = _texts[source][row];
                break;
            }

            default:
            {
                _integers[destination][row] = _integers[source][row];
                break;
            }
        }
    }

    /// <summary>Copies stored record lanes.</summary>
    /// <param name="values">Stored record values.</param>
    /// <param name="row">Batch row.</param>
    /// <exception cref="InvalidOperationException">The plan supplied an unknown storage kind.</exception>
    private void Read(object?[] values, int row)
    {
        for (var slot = 0; slot < _columns.Length; slot++)
        {
            var (offset, kind) = _columns[slot];
            if (offset < 0 || values[offset] is not { } value)
            {
                continue;
            }

            _validity[slot][row / VectorColumns.BitsPerWord] |= 1UL << (row % VectorColumns.BitsPerWord);
            Store(slot, row, kind, value);
        }
    }

    /// <summary>Unboxes one non-null value according to the bound column.</summary>
    /// <param name="slot">Column position.</param>
    /// <param name="row">Batch position.</param>
    /// <param name="kind">Stored type.</param>
    /// <param name="value">Non-null stored value.</param>
    /// <exception cref="InvalidOperationException">The plan supplied an unknown storage kind.</exception>
    private void Store(int slot, int row, SqlVectorizedKind kind, object value)
    {
        switch (kind)
        {
            case SqlVectorizedKind.Boolean:
            {
                _integers[slot][row] = (bool)value ? 1L : 0L;
                break;
            }

            case SqlVectorizedKind.Int32:
            {
                _integers[slot][row] = (int)value;
                break;
            }

            case SqlVectorizedKind.Int64:
            {
                _integers[slot][row] = (long)value;
                break;
            }

            case SqlVectorizedKind.Double:
            {
                _doubles[slot][row] = (double)value;
                break;
            }

            case SqlVectorizedKind.Text:
            {
                _texts[slot][row] = (string)value;
                break;
            }

            case SqlVectorizedKind.Int8:
            {
                _integers[slot][row] = (sbyte)value;
                break;
            }

            case SqlVectorizedKind.Int16:
            {
                _integers[slot][row] = (short)value;
                break;
            }

            case SqlVectorizedKind.UInt8:
            {
                _integers[slot][row] = (byte)value;
                break;
            }

            case SqlVectorizedKind.UInt16:
            {
                _integers[slot][row] = (ushort)value;
                break;
            }

            case SqlVectorizedKind.UInt32:
            {
                _integers[slot][row] = (uint)value;
                break;
            }

            default:
                throw new InvalidOperationException("Unsupported vectorized scan type.");
        }
    }

    /// <summary>Clears validity and retained text before loading another batch.</summary>
    private void Reset()
    {
        foreach (var mask in _validity)
        {
            Array.Clear(mask);
        }

        foreach (var texts in _texts)
        {
            Array.Clear(texts);
        }

        Count = 0;
    }
}
