// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Retains a stable ordered prefix of completed aggregate outputs.</summary>
internal sealed class SqlGroupTopN
{
    /// <summary>Statement limits captured before accepting aggregate outputs.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>Completed output ordering.</summary>
    private readonly SqlOrder[] _order;

    /// <summary>Maximum retained outputs, computed without integer overflow.</summary>
    private readonly long _capacity;

    /// <summary>Worst retained output at the root.</summary>
    private readonly PriorityQueue<byte, (Dictionary<string, object?> Row, long Position)>? _heap;

    /// <summary>Full-sort fallback for prefixes that cannot bound an integer-sized buffer.</summary>
    private readonly List<(Dictionary<string, object?> Row, long Position)>? _rows;

    /// <summary>Enumeration cancellation.</summary>
    private readonly CancellationToken _token;

    /// <summary>Next stable group position.</summary>
    private long _position;

    /// <summary>Initializes a new instance of the <see cref="SqlGroupTopN"/> class.</summary>
    /// <param name="order">Completed output keys.</param>
    /// <param name="limit">Maximum output rows.</param>
    /// <param name="offset">Skipped ordered rows.</param>
    /// <param name="token">Cancellation.</param>
    internal SqlGroupTopN(SqlOrder[] order, int limit, int offset, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentOutOfRangeException.ThrowIfZero(order.Length);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        _order = order;
        _capacity = limit == 0 ? 0 : (long)limit + offset;
        _token = token;
        _heap = _capacity < int.MaxValue
            ? new(Comparer<(Dictionary<string, object?> Row, long Position)>.Create((first, second) => Compare(second, first)))
            : null;
        _rows = _heap is null ? [] : null;
    }

    /// <summary>Gets the retained output count independently of aggregate state.</summary>
    internal int Count => _heap?.Count ?? _rows!.Count;

    /// <summary>Consumes one already evaluated group projection.</summary>
    /// <param name="row">Completed output.</param>
    internal void Add(Dictionary<string, object?> row)
    {
        ArgumentNullException.ThrowIfNull(row);
        _token.ThrowIfCancellationRequested();
        var item = (row, _position);
        _position++;
        if (_heap is null)
        {
            _limits.CheckBuffer(Count + 1L);
            _rows!.Add(item);
            return;
        }

        if (_heap.Count < _capacity)
        {
            _limits.CheckBuffer(_heap.Count + 1L);
            _heap.Enqueue(0, item);
        }
        else if (_heap.TryPeek(out _, out var worst) && Compare(item, worst) < 0)
        {
            _ = _heap.DequeueEnqueue(0, item);
        }
    }

    /// <summary>Sorts the retained prefix in final stable order.</summary>
    /// <returns>At most limit plus offset completed outputs.</returns>
    internal List<Dictionary<string, object?>> Finish()
    {
        _token.ThrowIfCancellationRequested();
        if (_heap is null)
        {
            var rows = _rows!;
            AsyncWork.Sort(rows, Compare, _token);
            return rows.ConvertAll(static item => item.Row);
        }

        var results = new List<Dictionary<string, object?>>(_heap.Count);
        CollectionsMarshal.SetCount(results, _heap.Count);
        for (var index = results.Count - 1; index >= 0; index--)
        {
            _token.ThrowIfCancellationRequested();
            _ = _heap.TryDequeue(out _, out var item);
            results[index] = item.Row;
        }

        return results;
    }

    /// <summary>Compares cached keys and then original group positions.</summary>
    /// <param name="left">First output.</param>
    /// <param name="right">Second output.</param>
    /// <returns>Stable relative order.</returns>
    private int Compare((Dictionary<string, object?> Row, long Position) left, (Dictionary<string, object?> Row, long Position) right)
    {
        foreach (var key in _order)
        {
            var result = key.Compare(left.Row[key.Name], right.Row[key.Name]);
            if (result != 0)
            {
                return result;
            }
        }

        return left.Position.CompareTo(right.Position);
    }
}
