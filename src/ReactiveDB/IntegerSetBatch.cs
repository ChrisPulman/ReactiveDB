// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A set of borrowed integer columns with the same logical count.</summary>
/// <remarks>Column descriptors are copied. Keep their backing buffers stable while using the batch.</remarks>
[System.Diagnostics.DebuggerDisplay("Rows = {Count}, Columns = {ColumnCount}")]
public sealed class IntegerSetBatch
{
    /// <summary>Column descriptors in key order.</summary>
    private readonly IntegerBatch[] _columns;

    /// <summary>Initializes a new instance of the <see cref="IntegerSetBatch"/> class.</summary>
    /// <param name="columns">Columns with equal logical counts.</param>
    /// <exception cref="ArgumentException">No columns are supplied or the logical counts differ.</exception>
    public IntegerSetBatch(params ReadOnlySpan<IntegerBatch> columns)
    {
        if (columns.IsEmpty)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        var count = columns[0].Count;
        foreach (var column in columns)
        {
            if (column.Count != count)
            {
                throw new ArgumentException("Every column must have the same logical count.", nameof(columns));
            }
        }

        _columns = columns.ToArray();
        Count = count;
    }

    /// <summary>Initializes a new instance of the <see cref="IntegerSetBatch"/> class. Copies selected rows into owned columns.</summary>
    /// <param name="input">Bound input batch.</param>
    /// <param name="offset">Logical start of the block.</param>
    /// <param name="selected">Shared acceptance bitmap.</param>
    /// <param name="count">Number of set bits.</param>
    internal IntegerSetBatch(IntegerSetBatch input, int offset, ReadOnlySpan<ulong> selected, int count)
    {
        Count = count;
        _columns = new IntegerBatch[input.ColumnCount];
        for (var column = 0; column < _columns.Length; column++)
        {
            _columns[column] = IntegerSetExtensions.Compact(input[column], offset, selected, count);
        }
    }

    /// <summary>Gets the number of logical lanes in each column.</summary>
    public int Count { get; }

    /// <summary>Gets the number of columns.</summary>
    public int ColumnCount => _columns.Length;

    /// <summary>Gets the column at the specified index.</summary>
    /// <param name="index">The zero-based column index.</param>
    /// <returns>The borrowed column descriptor.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is outside the columns.</exception>
    public IntegerBatch this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _columns.Length);
            return _columns[index];
        }
    }
}
