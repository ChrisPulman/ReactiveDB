// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Reads selected records from indexed containers.</summary>
public static partial class AvroFile
{
    /// <summary>Reads one indexed block as physical records.</summary>
    /// <param name="source">Separate readable seekable stream for this scan of the same unchanged file.</param>
    /// <param name="index">Index built from that file.</param>
    /// <param name="blockIndex">Zero-based block ordinal.</param>
    /// <returns>Requested records in file order. The stream remains open.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadBlockAsync(
        Stream source,
        AvroFileIndex index,
        int blockIndex) =>
        ReadBlockAsync(source, index, blockIndex, CancellationToken.None);

    /// <summary>Reads one indexed block as physical records.</summary>
    /// <param name="source">Separate readable seekable stream for this scan of the same unchanged file.</param>
    /// <param name="index">Index built from that file.</param>
    /// <param name="blockIndex">Zero-based block ordinal.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Requested records in file order. The stream remains open.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadBlockAsync(
        Stream source,
        AvroFileIndex index,
        int blockIndex,
        CancellationToken cancellationToken)
    {
        var block = ValidateBlock(source, index, blockIndex);
        return ScanIndexAsync(source, index, block.FirstRecord, block.RecordCount, false, null, cancellationToken);
    }

    /// <summary>Reads one indexed block as logical records.</summary>
    /// <param name="source">Separate readable seekable stream for this scan of the same unchanged file.</param>
    /// <param name="index">Index built from that file.</param>
    /// <param name="blockIndex">Zero-based block ordinal.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Requested records in file order. The stream remains open.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadBlockLogicalAsync(
        Stream source,
        AvroFileIndex index,
        int blockIndex,
        CancellationToken cancellationToken)
    {
        var block = ValidateBlock(source, index, blockIndex);
        return ScanIndexAsync(source, index, block.FirstRecord, block.RecordCount, true, null, cancellationToken);
    }

    /// <summary>Reads a contiguous indexed range as physical records.</summary>
    /// <param name="source">Separate readable seekable stream for this scan of the same unchanged file.</param>
    /// <param name="index">Index built from that file.</param>
    /// <param name="firstRecord">Zero-based ordinal of the first record to return.</param>
    /// <param name="recordCount">Number of records to return.</param>
    /// <returns>Requested records in file order. The stream remains open.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRangeAsync(
        Stream source,
        AvroFileIndex index,
        long firstRecord,
        long recordCount) =>
        ReadRangeAsync(source, index, firstRecord, recordCount, CancellationToken.None);

    /// <summary>Reads a contiguous indexed range as physical records.</summary>
    /// <param name="source">Separate readable seekable stream for this scan of the same unchanged file.</param>
    /// <param name="index">Index built from that file.</param>
    /// <param name="firstRecord">Zero-based ordinal of the first record to return.</param>
    /// <param name="recordCount">Number of records to return.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Requested records in file order. The stream remains open.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRangeAsync(
        Stream source,
        AvroFileIndex index,
        long firstRecord,
        long recordCount,
        CancellationToken cancellationToken)
    {
        ValidateRange(source, index, firstRecord, recordCount);
        return ScanIndexAsync(source, index, firstRecord, recordCount, false, null, cancellationToken);
    }

    /// <summary>Reads a contiguous indexed range as logical records.</summary>
    /// <param name="source">Separate readable seekable stream for this scan of the same unchanged file.</param>
    /// <param name="index">Index built from that file.</param>
    /// <param name="firstRecord">Zero-based ordinal of the first record to return.</param>
    /// <param name="recordCount">Number of records to return.</param>
    /// <param name="cancellationToken">Read cancellation.</param>
    /// <returns>Requested records in file order. The stream remains open.</returns>
    public static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadRangeLogicalAsync(
        Stream source,
        AvroFileIndex index,
        long firstRecord,
        long recordCount,
        CancellationToken cancellationToken)
    {
        ValidateRange(source, index, firstRecord, recordCount);
        return ScanIndexAsync(source, index, firstRecord, recordCount, true, null, cancellationToken);
    }
}
