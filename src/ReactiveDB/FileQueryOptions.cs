// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounds whole-file materialization by SQL file table functions.</summary>
[System.Diagnostics.DebuggerDisplay("Maximum whole-file bytes: {MaxWholeFileBytes}")]
public sealed partial class FileQueryOptions
{
    /// <summary>Default whole-file byte limit of sixteen mebibytes.</summary>
    private const int DefaultMaximumBytes = 16 * 1024 * 1024;

    /// <summary>Initializes a new instance of the <see cref="FileQueryOptions"/> class.</summary>
    /// <param name="maxWholeFileBytes">Maximum bytes read from each whole-file input, including zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">The limit is negative or exceeds the maximum array length.</exception>
    public FileQueryOptions(int maxWholeFileBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxWholeFileBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxWholeFileBytes, Array.MaxLength);
        MaxWholeFileBytes = maxWholeFileBytes;
    }

    /// <summary>Gets the maximum number of bytes materialized per whole-file input.</summary>
    public int MaxWholeFileBytes { get; }

    /// <summary>Gets or initializes an observer of ignored CSV data errors during query execution.</summary>
    /// <remarks>
    /// The file name is relative to the granted root, using forward slashes. Record numbers restart for each file and include
    /// header and skipped records. Schema discovery does not invoke the observer.
    /// </remarks>
    public Action<string, CsvReject>? CsvRejected { get; init; }

    /// <summary>Gets or initializes the observer of masked diagnostics for skipped records within the reporting limit.</summary>
    public Action<FileDiagnostic>? Rejected { get; init; }

    /// <summary>Gets or initializes pruning controls for local Parquet files.</summary>
    /// <remarks>The row-group index restarts at zero for each file. Schema discovery never invokes the observer.</remarks>
    public ParquetScanOptions? ParquetScan { get; init; }

    /// <summary>Gets the shared immutable default options.</summary>
    internal static FileQueryOptions Default { get; } = new(DefaultMaximumBytes);
}
