// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Configures SQL Parquet data scans.</summary>
[System.Diagnostics.DebuggerDisplay("Row-group pruning: {EnableRowGroupPruning}")]
public sealed class ParquetScanOptions
{
    /// <summary>Gets or initializes whether SQL data scans may skip row groups using metadata.</summary>
    public bool EnableRowGroupPruning { get; init; } = true;

    /// <summary>Gets or initializes whether signed integer equality predicates can consult Bloom filters when pruning is enabled.</summary>
    public bool EnableBloomFilterPruning { get; init; } = true;

    /// <summary>Gets or initializes whether flat signed integer predicates may skip indexed data pages.</summary>
    public bool EnablePageIndexPruning { get; init; } = true;

    /// <summary>Gets or initializes a callback receiving the zero-based row group and number of indexed data pages excluded.</summary>
    public Action<int, long>? PagesSkipped { get; init; }

    /// <summary>Gets or initializes the optional name of a zero-based physical file row number column.</summary>
    public string? FileRowNumber { get; init; }

    /// <summary>
    /// Gets or initializes how future logical types are read. True returns raw physical values,
    /// false rejects the annotation, and null uses the read limits policy or legacy behavior.
    /// </summary>
    public bool? ReadUnknownLogicalTypesAsPhysical { get; init; }

    /// <summary>
    /// Gets or initializes the SQL data scan callback receiving the zero-based row-group index
    /// and a flag that is true exactly when the row group was skipped.
    /// </summary>
    public Action<int, bool>? RowGroupVisited { get; init; }
}
