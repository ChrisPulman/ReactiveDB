// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Specifies cumulative limits for each enumeration of an Arrow IPC stream or file.</summary>
[System.Diagnostics.DebuggerDisplay("Bytes = {MaxBytes}, Rows = {MaxRows}, Cells = {MaxCells}, DecodedBytes = {MaxDecodedBytes}")]
public sealed class ArrowReadLimits
{
    /// <summary>Initializes a new instance of the <see cref="ArrowReadLimits"/> class.</summary>
    /// <param name="maxBytes">Maximum encoded bytes in the stream or file.</param>
    /// <param name="maxRows">Maximum total rows across record batches.</param>
    /// <param name="maxCells">Maximum total record cells and dictionary entries.</param>
    /// <exception cref="ArgumentOutOfRangeException">Any limit is zero or negative.</exception>
    public ArrowReadLimits(long maxBytes, long maxRows, long maxCells)
        : this(maxBytes, maxRows, maxCells, long.MaxValue)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ArrowReadLimits"/> class.</summary>
    /// <param name="maxBytes">Maximum encoded bytes in the stream or file.</param>
    /// <param name="maxRows">Maximum total rows across record batches.</param>
    /// <param name="maxCells">Maximum total record cells and dictionary entries.</param>
    /// <param name="maxDecodedBytes">Maximum cumulative decoded bytes in compressed batches.</param>
    /// <exception cref="ArgumentOutOfRangeException">Any limit is zero or negative.</exception>
    public ArrowReadLimits(long maxBytes, long maxRows, long maxCells, long maxDecodedBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCells);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDecodedBytes);
        MaxBytes = maxBytes;
        MaxRows = maxRows;
        MaxCells = maxCells;
        MaxDecodedBytes = maxDecodedBytes;
    }

    /// <summary>Gets the maximum file length or stream bytes consumed, including the schema, framing and any end marker.</summary>
    public long MaxBytes { get; }

    /// <summary>Gets the maximum total number of record rows, excluding dictionary entries.</summary>
    public long MaxRows { get; }

    /// <summary>Gets the maximum total number of record cells and dictionary entries, including nulls, replacements and deltas.</summary>
    public long MaxCells { get; }

    /// <summary>Gets the maximum cumulative decoded bytes in compressed batches, including uncompressed fallback buffers.</summary>
    public long MaxDecodedBytes { get; }
}
