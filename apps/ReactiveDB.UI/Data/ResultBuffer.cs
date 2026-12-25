// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Append-only row storage written by one producer and read concurrently without locks.</summary>
internal sealed class ResultBuffer
{
    /// <summary>Rows per chunk as a power of two.</summary>
    private const int ChunkShift = 8;

    /// <summary>Rows in each chunk.</summary>
    private const int ChunkSize = 1 << ChunkShift;

    /// <summary>Chunks allocated by the first directory.</summary>
    private const int InitialChunks = 4;

    /// <summary>Chunk directory, replaced by a larger copy as it fills.</summary>
    private object?[][][] _chunks = new object?[InitialChunks][][];

    /// <summary>Published row count.</summary>
    private int _count;

    /// <summary>Initializes a new instance of the <see cref="ResultBuffer"/> class.</summary>
    /// <param name="columns">Column names shared with the producer.</param>
    internal ResultBuffer(ColumnNames columns) => Columns = columns;

    /// <summary>Gets the column names.</summary>
    internal ColumnNames Columns { get; }

    /// <summary>Gets the number of rows that can be read.</summary>
    internal int Count => Volatile.Read(ref _count);

    /// <summary>Appends a row and then publishes it to readers. Only one producer can call this method.</summary>
    /// <param name="row">Row values owned by the buffer.</param>
    internal void Add(object?[] row)
    {
        var index = _count;
        var chunk = index >> ChunkShift;
        var chunks = _chunks;
        if (chunk == chunks.Length)
        {
            Array.Resize(ref chunks, chunks.Length << 1);
            Volatile.Write(ref _chunks, chunks);
        }

        chunks[chunk] ??= new object?[ChunkSize][];
        chunks[chunk][index & (ChunkSize - 1)] = row;
        Volatile.Write(ref _count, index + 1);
    }

    /// <summary>Gets a published row.</summary>
    /// <param name="index">Zero-based row below <see cref="Count"/>.</param>
    /// <returns>The stored values.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row has not been published.</exception>
    internal object?[] Row(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        return Volatile.Read(ref _chunks)[index >> ChunkShift][index & (ChunkSize - 1)];
    }

    /// <summary>Gets a value, treating columns discovered after the row as null.</summary>
    /// <param name="row">Zero-based row.</param>
    /// <param name="column">Zero-based column.</param>
    /// <returns>The stored value.</returns>
    internal object? Cell(int row, int column)
    {
        var values = Row(row);
        return column < values.Length ? values[column] : null;
    }
}
