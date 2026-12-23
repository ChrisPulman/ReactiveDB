// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Exposes a contiguous batch of decoded ORC rows as column slices.</summary>
[System.Diagnostics.DebuggerDisplay("Offset = {Offset}, Rows = {RowCount}")]
public sealed class OrcBatch
{
    /// <summary>Decoded field arrays retained by this batch.</summary>
    private readonly object?[][] _fields;

    /// <summary>First retained position within each decoded field.</summary>
    private readonly int _start;

    /// <summary>Initializes a new instance of the <see cref="OrcBatch"/> class.</summary>
    /// <param name="names">Shared read-only projection.</param>
    /// <param name="fields">Decoded column arrays.</param>
    /// <param name="start">First position within the decoded arrays.</param>
    /// <param name="rowCount">Number of rows in this batch.</param>
    /// <param name="offset">Absolute zero-based row offset in the file.</param>
    internal OrcBatch(IReadOnlyList<string> names, object?[][] fields, int start, int rowCount, ulong offset)
    {
        _fields = fields;
        _start = start;
        RowCount = rowCount;
        Offset = offset;
        FieldNames = names;
    }

    /// <summary>Gets the absolute zero-based row offset in the ORC file.</summary>
    public ulong Offset { get; }

    /// <summary>Gets the number of rows in this batch.</summary>
    public int RowCount { get; }

    /// <summary>Gets an immutable snapshot of the ordered field names.</summary>
    public IReadOnlyList<string> FieldNames { get; }

    /// <summary>Gets the decoded column values restricted to this batch's rows.</summary>
    /// <param name="ordinal">Zero-based field ordinal.</param>
    /// <returns>A read-only slice of the retained decoded values.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The ordinal is outside the available columns.</exception>
    public ReadOnlyMemory<object?> GetColumn(int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(ordinal, _fields.Length);
        return _fields[ordinal].AsMemory(_start, RowCount);
    }

    /// <summary>Materializes a dictionary only when requested by the row reader.</summary>
    /// <param name="index">Zero-based row within this batch.</param>
    /// <returns>A row dictionary.</returns>
    internal Dictionary<string, object?> Row(int index)
    {
        var row = new Dictionary<string, object?>(_fields.Length, StringComparer.Ordinal);
        for (var field = 0; field < _fields.Length; field++)
        {
            row.Add(FieldNames[field], _fields[field][_start + index]);
        }

        return row;
    }
}
