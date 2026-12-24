// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Projects fields from indexed object containers.</summary>
public static partial class AvroFile
{
    /// <summary>Reads selected top-level fields in request order across the indexed file.</summary>
    /// <param name="source">Independent seekable stream over the unchanged file.</param>
    /// <param name="index">Index for this container.</param>
    /// <param name="columns">Nonempty list of unique, case-sensitive writer field names.</param>
    /// <returns>Projected records in file order. The caller retains stream ownership.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadColumnsAsync(
        Stream source,
        AvroFileIndex index,
        IReadOnlyList<string> columns) =>
        ReadColumnsAsync(source, index, columns, CancellationToken.None);

    /// <summary>Reads selected top-level fields in request order across the indexed file.</summary>
    /// <param name="source">Independent seekable stream over the unchanged file.</param>
    /// <param name="index">Index for this container.</param>
    /// <param name="columns">Nonempty list of unique, case-sensitive writer field names.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Projected records in file order. The caller retains stream ownership.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadColumnsAsync(
        Stream source,
        AvroFileIndex index,
        IReadOnlyList<string> columns,
        CancellationToken cancellationToken)
    {
        ValidateIndexSource(source);
        ArgumentNullException.ThrowIfNull(index);
        return ScanIndexAsync(source, index, 0, index.RecordCount, false, SnapshotColumns(columns), cancellationToken);
    }

    /// <summary>Reads selected top-level fields in request order across the indexed file with logical conversions.</summary>
    /// <param name="source">Independent seekable stream over the unchanged file.</param>
    /// <param name="index">Index for this container.</param>
    /// <param name="columns">Nonempty list of unique, case-sensitive writer field names.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Projected records in file order. The caller retains stream ownership.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadColumnsLogicalAsync(
        Stream source,
        AvroFileIndex index,
        IReadOnlyList<string> columns,
        CancellationToken cancellationToken)
    {
        ValidateIndexSource(source);
        ArgumentNullException.ThrowIfNull(index);
        return ScanIndexAsync(source, index, 0, index.RecordCount, true, SnapshotColumns(columns), cancellationToken);
    }

    /// <summary>Reads selected top-level fields in request order over a record range.</summary>
    /// <param name="source">Independent seekable stream over the unchanged file.</param>
    /// <param name="index">Index for this container.</param>
    /// <param name="firstRecord">Zero-based starting ordinal.</param>
    /// <param name="recordCount">Number of records to read.</param>
    /// <param name="columns">Nonempty list of unique, case-sensitive writer field names.</param>
    /// <returns>Projected records in file order. The caller retains stream ownership.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRangeColumnsAsync(
        Stream source,
        AvroFileIndex index,
        long firstRecord,
        long recordCount,
        IReadOnlyList<string> columns) =>
        ReadRangeColumnsAsync(source, index, firstRecord, recordCount, columns, CancellationToken.None);

    /// <summary>Reads selected top-level fields in request order over a record range.</summary>
    /// <param name="source">Independent seekable stream over the unchanged file.</param>
    /// <param name="index">Index for this container.</param>
    /// <param name="firstRecord">Zero-based starting ordinal.</param>
    /// <param name="recordCount">Number of records to read.</param>
    /// <param name="columns">Nonempty list of unique, case-sensitive writer field names.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Projected records in file order. The caller retains stream ownership.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRangeColumnsAsync(
        Stream source,
        AvroFileIndex index,
        long firstRecord,
        long recordCount,
        IReadOnlyList<string> columns,
        CancellationToken cancellationToken)
    {
        ValidateRange(source, index, firstRecord, recordCount);
        return ScanIndexAsync(source, index, firstRecord, recordCount, false, SnapshotColumns(columns), cancellationToken);
    }

    /// <summary>Reads selected top-level fields in request order over a record range with logical conversions.</summary>
    /// <param name="source">Independent seekable stream over the unchanged file.</param>
    /// <param name="index">Index for this container.</param>
    /// <param name="firstRecord">Zero-based starting ordinal.</param>
    /// <param name="recordCount">Number of records to read.</param>
    /// <param name="columns">Nonempty list of unique, case-sensitive writer field names.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Projected records in file order. The caller retains stream ownership.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRangeColumnsLogicalAsync(
        Stream source,
        AvroFileIndex index,
        long firstRecord,
        long recordCount,
        IReadOnlyList<string> columns,
        CancellationToken cancellationToken)
    {
        ValidateRange(source, index, firstRecord, recordCount);
        return ScanIndexAsync(source, index, firstRecord, recordCount, true, SnapshotColumns(columns), cancellationToken);
    }
}
