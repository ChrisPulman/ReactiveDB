// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Orders stored and computed keys from typed scan batches.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Bound ordering slot.</summary>
    private int _orderSlot = -1;

    /// <summary>Requested ordering policy.</summary>
    private SqlOrder _scanOrder;

    /// <summary>Matches SQL decimal-normalized ties and its NaN-above-infinity ordering without boxing.</summary>
    /// <param name="left">First DOUBLE key.</param>
    /// <param name="right">Second DOUBLE key.</param>
    /// <returns>SQL numeric comparison.</returns>
    internal static int CompareDouble(double left, double right) =>
        left > (double)decimal.MinValue && left < (double)decimal.MaxValue
        && right > (double)decimal.MinValue && right < (double)decimal.MaxValue
        && !SqlNumericKeys.Tiny(left) && !SqlNumericKeys.Tiny(right)
            ? ((decimal)left).CompareTo((decimal)right)
            : DoubleVectorKernel.Order(left, right);

    /// <summary>Binds a single stored numeric or text ordering key.</summary>
    /// <param name="order">Requested keys.</param>
    /// <param name="reader">Direct key selector.</param>
    /// <returns>Whether the ordering can use typed batches.</returns>
    internal bool Order(SqlOrder order, object reader)
    {
        if (order.Collation is not null)
        {
            return false;
        }

        _orderSlot = Slot(reader, false, true);
        _scanOrder = order;
        return _orderSlot >= 0;
    }

    /// <summary>Retains a stable ordered page from filtered typed batches.</summary>
    /// <param name="source">Input records.</param>
    /// <param name="limit">Page size.</param>
    /// <param name="offset">Skipped prefix.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Ordered page records.</returns>
    internal async ValueTask<SqlRecord[]> OrderedScanAsync(
        IAsyncEnumerable<SqlRecord> source,
        int limit,
        int offset,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var capacity = OrderedCapacity(limit, offset);
        using var keys = _secondarySteps.Length == 0 ? null : new SqlRetainedKeys(_secondarySteps);
        List<OrderedEntry>? rows = _fullSort || _distinctSlots is not null ? [] : null;
        var distinct = CreateOrderedDistinct(capacity, rows, keys);
        var heap = rows is not null ? null : new PriorityQueue<byte, OrderedEntry>(Comparer<OrderedEntry>.Create((first, second) => Compare(second, first, keys)));
        var cursor = source.GetAsyncEnumerator(token);
        var scan = new SqlVectorizedScan([.. _columns]);
        var records = ArrayPool<SqlRecord>.Shared.Rent(SqlVectorizedScan.Capacity);
        var selection = ArrayPool<int>.Shared.Rent(SqlVectorizedScan.Capacity);
        var scratch = RentScratch();
        using var computed = CreateOrderBatch();
        long position = 0;
        try
        {
            var more = true;
            while (more)
            {
                more = await scan.FillAsync(cursor, token, records).ConfigureAwait(false);
                _ = Interlocked.Add(ref _batches, scan.Count == 0 ? 0 : 1);
                position = RetainOrderedBatch(scan, records, (selection, scratch, computed, distinct), (heap, rows, keys), capacity, position, token);
            }
        }
        finally
        {
            ReturnScanBuffers(scan, records, selection, scratch);
            await cursor.DisposeAsync().ConfigureAwait(false);
        }

        return rows is null
            ? DrainOrderedPage(heap!, offset, token)
            : await SortPageAsync(rows, limit, offset, keys, token).ConfigureAwait(false);
    }

    /// <summary>Drains the retained page in final order.</summary>
    /// <param name="heap">Worst-first prefix.</param>
    /// <param name="offset">Skipped prefix.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Only the requested page.</returns>
    private static SqlRecord[] DrainOrderedPage(PriorityQueue<byte, OrderedEntry> heap, int offset, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var count = Math.Max(0, heap.Count - offset);
        var rows = new SqlRecord[count];
        for (var index = count - 1; index >= 0; index--)
        {
            token.ThrowIfCancellationRequested();
            _ = heap.TryDequeue(out _, out var item);
            rows[index] = item.Row;
        }

        return rows;
    }

    /// <summary>Stages secondary ordering values for a candidate.</summary>
    /// <param name="keys">Retained ordering storage.</param>
    /// <param name="computed">Computed lanes.</param>
    /// <param name="physical">Physical row index.</param>
    /// <returns>Candidate slot.</returns>
    private static int StageKeys(SqlRetainedKeys? keys, SqlComputedBatch? computed, int physical)
    {
        var slot = keys?.Candidate ?? 0;
        keys?.Write(slot, computed!, physical);
        return slot;
    }

    /// <summary>Allocates arithmetic lanes only when the ordered scan needs them.</summary>
    /// <returns>Batch storage for computed expressions, if needed.</returns>
    private SqlComputedBatch? CreateOrderBatch() =>
        _orderStep >= 0 || _secondarySteps.Length != 0 || _arithmeticFilter || _distinctSlots is not null ? CreateBatch() : null;

    /// <summary>Retains the best prefix from one filtered typed batch.</summary>
    /// <param name="scan">Typed input.</param>
    /// <param name="records">Source rows.</param>
    /// <param name="buffers">Predicate selection, scratch buffers and optional computed key batch.</param>
    /// <param name="output">Retained prefix or complete input.</param>
    /// <param name="capacity">Prefix bound.</param>
    /// <param name="position">Stable input position.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>The next stable position.</returns>
    private long RetainOrderedBatch(
        SqlVectorizedScan scan,
        SqlRecord[] records,
        (int[] Selection, int[][] Scratch, SqlComputedBatch? Computed, OrderedDistinct? Distinct) buffers,
        (PriorityQueue<byte, OrderedEntry>? Heap, List<OrderedEntry>? Rows, SqlRetainedKeys? Keys) output,
        long capacity,
        long position,
        CancellationToken token)
    {
        var (selection, scratch, computed, distinct) = buffers;
        computed?.Evaluate(scan, token);
        var count = _filter?.Select(scan, null, selection, scratch, _mode, (computed, records), token) ?? scan.Count;
        if (distinct is null)
        {
            SqlStatementLimits.Active.CheckBuffer(Math.Min(position + count, capacity));
        }

        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            var physical = _filter is null ? index : selection[index];
            var (valid, key) = _orderStep < 0 ? scan.OrderKey(_orderSlot, physical) : computed!.OrderKey(_orderStep, physical);
            var slot = StageKeys(output.Keys, computed, physical);
            var item = new OrderedEntry(records[physical], key, valid, slot, position);
            position++;
            if (distinct is not null)
            {
                distinct.Offer(scan, computed, physical, in item, output.Keys);
                continue;
            }

            RetainEntry(output, capacity, in item);
        }

        return position;
    }

    /// <summary>Determines the retained prefix, including all candidates for full sorts and ties.</summary>
    /// <param name="limit">Requested page size.</param>
    /// <param name="offset">Rows skipped after ordering.</param>
    /// <returns>Maximum candidate count before the statement buffer limit is applied.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private long OrderedCapacity(int limit, int offset) => _fullSort ? long.MaxValue : (long)limit + offset;

    /// <summary>Keeps a full-sort row or replaces the worst row of a bounded prefix.</summary>
    /// <param name="output">Execution-local retained rows and keys.</param>
    /// <param name="capacity">Maximum prefix length.</param>
    /// <param name="item">Candidate with its own free key slot.</param>
    private void RetainEntry(
        (PriorityQueue<byte, OrderedEntry>? Heap, List<OrderedEntry>? Rows, SqlRetainedKeys? Keys) output,
        long capacity,
        in OrderedEntry item)
    {
        if (output.Rows is { } rows)
        {
            rows.Add(item);
            output.Keys?.Advance(rows.Count);
            return;
        }

        var heap = output.Heap!;
        if (heap.Count < capacity)
        {
            heap.Enqueue(0, item);
            output.Keys?.Advance(heap.Count);
        }
        else
        {
            _ = heap.TryPeek(out _, out var worst);
            if (Compare(item, worst, output.Keys) < 0)
            {
                _ = heap.DequeueEnqueue(0, item);
                output.Keys?.Advance(worst.Slot);
            }
        }
    }

    /// <summary>Compares nullable typed keys and then stable positions.</summary>
    /// <param name="left">First retained row.</param>
    /// <param name="right">Second retained row.</param>
    /// <param name="keys">Execution-local calculated secondary values.</param>
    /// <returns>Requested ordering comparison.</returns>
    private int Compare(in OrderedEntry left, in OrderedEntry right, SqlRetainedKeys? keys)
    {
        var result = CompareKeys(left, right, keys);
        return result == 0 ? left.Position.CompareTo(right.Position) : result;
    }

    /// <summary>Compares all terms without breaking ties by input position.</summary>
    /// <param name="left">First row.</param>
    /// <param name="right">Second row.</param>
    /// <param name="keys">Execution-local calculated secondary values.</param>
    /// <returns>Zero for SQL peers.</returns>
    private int CompareKeys(in OrderedEntry left, in OrderedEntry right, SqlRetainedKeys? keys)
    {
        if (left.Valid != right.Valid)
        {
            return left.Valid == _scanOrder.NullsFirst ? 1 : -1;
        }

        var result = 0;
        if (left.Valid)
        {
            var (offset, kind) = _orderStep >= 0 ? (0, _steps![_orderStep].KeyKind) : _columns[_orderSlot];
            result = kind switch
            {
                SqlVectorizedKind.Text => SqlComparison.CompareText((string)left.Row.Values[offset]!, (string)right.Row.Values[offset]!),
                SqlVectorizedKind.Double => CompareDouble(BitConverter.Int64BitsToDouble(left.Key), BitConverter.Int64BitsToDouble(right.Key)),
                _ => left.Key.CompareTo(right.Key),
            };
            if (_scanOrder.Descending)
            {
                result = -result;
            }
        }

        return result == 0 ? CompareSecondary(in left, in right, keys) : result;
    }

    /// <summary>Resolves primary peers in the order of the remaining SQL terms.</summary>
    /// <param name="left">First retained row.</param>
    /// <param name="right">Second retained row.</param>
    /// <param name="keys">Computed secondary values.</param>
    /// <returns>Zero when all secondary terms are peers.</returns>
    private int CompareSecondary(in OrderedEntry left, in OrderedEntry right, SqlRetainedKeys? keys)
    {
        foreach (var term in _secondary)
        {
            var result = term.Offset < 0
                ? term.CompareComputed(keys!.Read(left.Slot, ~term.Offset), keys.Read(right.Slot, ~term.Offset))
                : term.Compare(left.Row, right.Row);
            if (result != 0)
            {
                return result;
            }
        }

        return 0;
    }

    /// <summary>One retained row with its typed key and stable position.</summary>
    /// <param name="Row">Source row.</param>
    /// <param name="Key">Integer key or raw DOUBLE bits.</param>
    /// <param name="Valid">Key validity.</param>
    /// <param name="Slot">Retained secondary key slot.</param>
    /// <param name="Position">Stable position.</param>
    private readonly record struct OrderedEntry(SqlRecord Row, long Key, bool Valid, int Slot, long Position);
}
