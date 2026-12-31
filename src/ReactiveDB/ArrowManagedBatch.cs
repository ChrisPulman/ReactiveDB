// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A managed row window over owned or explicitly borrowed Arrow column storage.</summary>
[System.Diagnostics.DebuggerDisplay("Length = {Length}, Columns = {ColumnCount}")]
public sealed class ArrowManagedBatch
{
    /// <summary>Start within the shared column storage.</summary>
    private readonly int _offset;

    /// <summary>Initializes a new instance of the <see cref="ArrowManagedBatch"/> class.</summary>
    /// <param name="fields">Validated stream schema.</param>
    /// <param name="columns">Decoded column storage.</param>
    /// <param name="offset">First visible row.</param>
    /// <param name="length">Visible row count.</param>
    /// <param name="borrowed">Whether the caller owns the column storage.</param>
    internal ArrowManagedBatch(ArrowIpcField[] fields, object?[][] columns, int offset, int length, bool borrowed = false)
    {
        Fields = fields;
        Columns = columns;
        _offset = offset;
        Length = length;
        IsBorrowed = borrowed;
    }

    /// <summary>Gets the number of rows in this window.</summary>
    public int Length { get; }

    /// <summary>Gets the number of fields.</summary>
    public int ColumnCount => Fields.Length;

    /// <summary>Gets whether caller-owned arrays must remain unchanged for this window's lifetime.</summary>
    public bool IsBorrowed { get; }

    /// <summary>Gets the shared stream schema.</summary>
    internal ArrowIpcField[] Fields { get; }

    /// <summary>Gets the decoded columns for row enumeration.</summary>
    internal object?[][] Columns { get; }

    /// <summary>Copies the visible rows and all mutable descendants into independently owned storage.</summary>
    /// <returns>An owned batch which remains valid after the caller reuses borrowed storage.</returns>
    public ArrowManagedBatch ToOwned()
    {
        var columns = new object?[ColumnCount][];
        for (var column = 0; column < ColumnCount; column++)
        {
            var values = new object?[Length];
            for (var row = 0; row < Length; row++)
            {
                values[row] = CopyValue(row, column);
            }

            columns[column] = values;
        }

        return new(Fields, columns, 0, Length);
    }

    /// <summary>Returns a field name.</summary>
    /// <param name="column">The field index.</param>
    /// <returns>The field name.</returns>
    public string GetName(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, ColumnCount);
        return Fields[column].Name;
    }

    /// <summary>Returns a field's Arrow decimal metadata.</summary>
    /// <param name="column">The field index.</param>
    /// <returns>The decimal type, or null for a non-decimal field.</returns>
    public ArrowDecimalType? GetDecimalType(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, ColumnCount);
        var field = Fields[column];
        while (field.Nested is { Kind: ArrowIpc.RunEndType } run)
        {
            field = run.Children[1];
        }

        return field.DecimalType;
    }

    /// <summary>Returns a value, preserving Arrow null validity.</summary>
    /// <param name="row">The window-relative row index.</param>
    /// <param name="column">The field index.</param>
    /// <returns>The value or null.</returns>
    public object? GetValue(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Length);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, ColumnCount);
        return CopyValue(row, column);
    }

    /// <summary>Creates a zero-copy row window, retaining the decoded storage.</summary>
    /// <param name="start">The window-relative start.</param>
    /// <param name="length">The number of rows.</param>
    /// <returns>A new managed window.</returns>
    public ArrowManagedBatch Slice(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, Length);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Length - start);
        return new(Fields, Columns, _offset + start, length, IsBorrowed);
    }

    /// <summary>Returns a read-only view of one logical column for synchronous encoding.</summary>
    /// <param name="column">Column index.</param>
    /// <param name="start">Window-relative start.</param>
    /// <param name="length">Rows in the requested chunk.</param>
    /// <returns>Borrowed values within the selected window.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<object?> Window(int column, int start, int length) => Columns[column].AsSpan(_offset + start, length);

    /// <summary>Copies only declared fields when traversing caller-owned containers.</summary>
    /// <param name="row">The window-relative row index.</param>
    /// <param name="column">The field index.</param>
    /// <returns>The independent value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private object? CopyValue(int row, int column)
    {
        var value = Columns[column][_offset + row];
        return IsBorrowed ? ArrowIpc.SnapshotBorrowedValue(value, Fields[column]) : ArrowIpc.CopyNested(value);
    }
}
