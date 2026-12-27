// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Optional fields and mappings for one Iceberg scan.</summary>
[System.Diagnostics.DebuggerDisplay("RowId = {IncludeRowId}, LastUpdated = {IncludeLastUpdatedSequenceNumber}")]
public sealed record IcebergReadOptions
{
    /// <summary>Gets a mapping from a file path and stable field ID to nested physical names, required by equality deletes. It returns null only for fields absent from older data files.</summary>
    public Func<string, int, IReadOnlyList<string>?>? ResolveField { get; init; }

    /// <summary>Gets a value indicating whether each row has a nullable 64-bit <c>_row_id</c> value. This requires metadata format version 3.</summary>
    public bool IncludeRowId { get; init; }

    /// <summary>Gets a value indicating whether each row has a 64-bit <c>_last_updated_sequence_number</c> value. This requires metadata format version 3.</summary>
    public bool IncludeLastUpdatedSequenceNumber { get; init; }

    /// <summary>Gets a value indicating whether physical rows contain SQL values instead of the value types of their file format.</summary>
    internal bool HasSqlValues { get; init; }
}
