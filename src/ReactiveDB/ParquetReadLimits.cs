// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Specifies cumulative limits for each enumeration of a Parquet file.</summary>
[System.Diagnostics.DebuggerDisplay("File bytes = {MaxFileBytes}, Rows = {MaxRows}, Values = {MaxValues}, Decoded bytes = {MaxDecodedBytes}")]
public sealed class ParquetReadLimits
{
    /// <summary>Initializes a new instance of the <see cref="ParquetReadLimits"/> class.</summary>
    /// <param name="maxFileBytes">Maximum file length in bytes.</param>
    /// <param name="maxRows">Maximum rows in the selected row groups.</param>
    /// <param name="maxValues">Maximum physical values and dictionary entries.</param>
    /// <param name="maxDecodedBytes">Maximum uncompressed page payload bytes.</param>
    /// <exception cref="ArgumentOutOfRangeException">Any limit is zero or negative.</exception>
    public ParquetReadLimits(long maxFileBytes, long maxRows, long maxValues, long maxDecodedBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFileBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxValues);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDecodedBytes);
        MaxFileBytes = maxFileBytes;
        MaxRows = maxRows;
        MaxValues = maxValues;
        MaxDecodedBytes = maxDecodedBytes;
    }

    /// <summary>Gets the maximum length of the entire input file, including its footer.</summary>
    public long MaxFileBytes { get; }

    /// <summary>Gets the maximum total rows in groups remaining after pruning, before row filtering.</summary>
    public long MaxRows { get; }

    /// <summary>Gets the maximum total physical values in selected chunks, including nulls, repeated positions and dictionary entries.</summary>
    public long MaxValues { get; }

    /// <summary>Gets the maximum total uncompressed page payload bytes, including level data and dictionary pages but excluding headers.</summary>
    public long MaxDecodedBytes { get; }

    /// <summary>Gets or initializes how future logical types are read. True returns raw physical values, false rejects the annotation, and null uses legacy behavior.</summary>
    public bool? ReadUnknownLogicalTypesAsPhysical { get; init; }
}
