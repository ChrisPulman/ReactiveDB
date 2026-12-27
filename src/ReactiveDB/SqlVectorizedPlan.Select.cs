// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Streams direct column projections through the batch predicate kernels.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Whether this plan streams direct projections rather than reducing rows.</summary>
    private bool _projection;

    /// <summary>Binds a direct-column scan with an optional typed predicate.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="layout">Direct table layout, or null for other sources.</param>
    /// <param name="names">Projected labels.</param>
    /// <param name="columns">Bound projection readers, including aliases.</param>
    /// <param name="filter">WHERE text.</param>
    /// <param name="scanColumns">Input readers visible to WHERE when an alias hides one, or null to use the projection readers.</param>
    /// <returns>A lowered plan, or null for the row engine.</returns>
    internal static SqlVectorizedPlan? Select<T>(
        SqlLayout? layout,
        string[] names,
        Dictionary<string, Func<T, object?>> columns,
        string filter,
        Dictionary<string, Func<T, object?>>? scanColumns = null)
    {
        if (layout is null || !SqlVectorization.Enabled)
        {
            return null;
        }

        var plan = new SqlVectorizedPlan(layout, SqlVectorization.Mode) { _projection = true };
        for (var index = 0; index < names.Length; index++)
        {
            if (!plan.BindOutput(columns[names[index]], index, names.Length))
            {
                return null;
            }
        }

        return filter.Length == 0 || plan.Filter(filter, name => (scanColumns ?? columns).GetValueOrDefault(name)) ? plan : null;
    }

    /// <summary>Streams matching records in source order without reading beyond the requested page.</summary>
    /// <typeparam name="T">Table row type.</typeparam>
    /// <param name="projector">Bound output fields.</param>
    /// <param name="conversions">Optional set operand conversions.</param>
    /// <param name="source">Source records.</param>
    /// <param name="limit">Maximum output rows.</param>
    /// <param name="offset">Matching rows to skip.</param>
    /// <param name="token">Cancellation between input and output records.</param>
    /// <returns>Records retained by the predicate and page.</returns>
    internal async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ScanAsync<T>(
        SqlRowProjector<T> projector,
        Func<object, object?>?[]? conversions,
        IAsyncEnumerable<SqlRecord> source,
        long limit,
        int offset,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var seen = _distinctSlots is null ? null : new SqlIntegerSetLanes(_distinctSlots.Length);
        using var computed = CreateBatch();
        var projection = Computed ? computed : null;
        var cursor = source.GetAsyncEnumerator(token);
        var scan = new SqlVectorizedScan([.. _columns]);
        var records = ArrayPool<SqlRecord>.Shared.Rent(SqlVectorizedScan.Capacity);
        var selection = ArrayPool<int>.Shared.Rent(SqlVectorizedScan.Capacity);
        var scratch = RentScratch();
        try
        {
            while (limit > 0)
            {
                var capacity = (int)Math.Min(SqlVectorizedScan.Capacity, Math.Min(limit, SqlVectorizedScan.Capacity) + offset);
                var more = await scan.FillAsync(cursor, token, records, capacity).ConfigureAwait(false);
                var count = MatchBatch(scan, selection, scratch, computed, records, token);
                var skip = SkipMatches(seen, count, ref offset);
                for (var index = skip; index < count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    var physical = _filter is null ? index : selection[index];
                    if (seen is not null && !AcceptDistinct(scan, computed, physical, seen, ref offset))
                    {
                        continue;
                    }

                    yield return projector.ProjectScan((T)(object)records[physical], conversions, projection, physical);
                    limit--;
                }

                if (!more)
                {
                    yield break;
                }
            }
        }
        finally
        {
            ReturnScanBuffers(scan, records, selection, scratch);
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Consumes whole predicate matches unless distinct keys must be probed first.</summary>
    /// <param name="seen">Distinct state, if filtering duplicates.</param>
    /// <param name="count">Predicate matches in this batch.</param>
    /// <param name="offset">Remaining output offset.</param>
    /// <returns>First match that requires evaluation.</returns>
    private static int SkipMatches(SqlIntegerSetLanes? seen, int count, ref int offset)
    {
        var skip = seen is null ? Math.Min(offset, count) : 0;
        offset -= skip;
        return skip;
    }

    /// <summary>Releases the scan and clears all borrowed page and predicate storage.</summary>
    /// <param name="scan">Typed column buffers.</param>
    /// <param name="records">Source rows.</param>
    /// <param name="selection">Matching row indices.</param>
    /// <param name="scratch">Predicate workspace.</param>
    private static void ReturnScanBuffers(SqlVectorizedScan scan, SqlRecord[] records, int[] selection, int[][] scratch)
    {
        scan.Dispose();
        ArrayPool<SqlRecord>.Shared.Return(records, clearArray: true);
        ArrayPool<int>.Shared.Return(selection, clearArray: true);
        foreach (var buffer in scratch)
        {
            ArrayPool<int>.Shared.Return(buffer, clearArray: true);
        }
    }

    /// <summary>Checks selector identity without treating computed expressions as stored columns.</summary>
    /// <param name="layout">Scanned table layout.</param>
    /// <param name="reader">Bound output reader.</param>
    /// <returns>Whether the reader is a direct column selector.</returns>
    private static bool IsColumn(SqlLayout layout, object reader)
    {
        foreach (var selector in layout.Selectors.Values)
        {
            if (ReferenceEquals(selector, reader))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Filters one scan and evaluates projected values for matching batches.</summary>
    /// <param name="scan">Scan buffers.</param>
    /// <param name="selection">Matching positions.</param>
    /// <param name="scratch">Predicate workspace.</param>
    /// <param name="computed">Expression workspace.</param>
    /// <param name="records">Original rows in physical order.</param>
    /// <param name="token">Cancellation request.</param>
    /// <returns>Number of matches.</returns>
    private int MatchBatch(SqlVectorizedScan scan, int[] selection, int[][] scratch, SqlComputedBatch? computed, SqlRecord[] records, CancellationToken token)
    {
        _ = Interlocked.Add(ref _batches, scan.Count == 0 ? 0 : 1);
        if (_arithmeticFilter)
        {
            computed!.Evaluate(scan, token);
        }

        var count = _filter?.Select(scan, null, selection, scratch, _mode, (computed, records), token) ?? scan.Count;
        if (!_arithmeticFilter && count > 0)
        {
            computed?.Evaluate(scan, token);
        }

        return count;
    }

    /// <summary>Rents one selection per predicate buffer.</summary>
    /// <returns>Selections owned by the current enumeration.</returns>
    private int[][] RentScratch()
    {
        var scratch = new int[_buffers][];
        for (var index = 0; index < scratch.Length; index++)
        {
            scratch[index] = ArrayPool<int>.Shared.Rent(SqlVectorizedScan.Capacity);
        }

        return scratch;
    }
}
