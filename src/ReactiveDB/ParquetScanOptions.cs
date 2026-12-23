// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Configures row-group pruning and observation for SQL Parquet data scans.</summary>
[System.Diagnostics.DebuggerDisplay("Row-group pruning: {EnableRowGroupPruning}")]
public sealed class ParquetScanOptions
{
    /// <summary>Gets or initializes whether SQL data scans may skip row groups using metadata.</summary>
    public bool EnableRowGroupPruning { get; init; } = true;

    /// <summary>Gets or initializes whether signed integer equality predicates can consult Bloom filters when pruning is enabled.</summary>
    public bool EnableBloomFilterPruning { get; init; } = true;

    /// <summary>
    /// Gets or initializes the SQL data scan callback receiving the zero-based row-group index
    /// and a flag that is true exactly when the row group was skipped.
    /// </summary>
    public Action<int, bool>? RowGroupVisited { get; init; }
}
