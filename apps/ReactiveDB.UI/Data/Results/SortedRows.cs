// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Results;

/// <summary>The rows of a finished result in the order of one column. The rows themselves stay where they are.</summary>
internal sealed class SortedRows : IRowSource
{
    /// <summary>Most rows that can be sorted, which limits the memory for their values and the time to read them in another order.</summary>
    internal const int MaximumRows = 1_000_000;

    /// <summary>Most rows read together by <see cref="ScanAsync"/>, so that a page is decoded once for many of its rows.</summary>
    private const int BatchRows = 16_384;

    /// <summary>Most values read together.</summary>
    private const int BatchValues = 500_000;

    /// <summary>Most rows kept for the view. Neighbors come from different pages, so the pages around the visible rows do not fit into the cache of the result.</summary>
    private const int MaximumKept = 1024;

    /// <summary>Positions of the rows in their new order.</summary>
    private readonly int[] _order;

    /// <summary>Protects the kept rows.</summary>
    private readonly Lock _gate = new();

    /// <summary>Rows that a view asked for.</summary>
    private readonly Dictionary<int, object?[]> _kept = [];

    /// <summary>Initializes a new instance of the <see cref="SortedRows"/> class.</summary>
    /// <param name="rows">Rows in their original order, which the caller owns.</param>
    /// <param name="column">Column that decides.</param>
    /// <param name="isDescending">Whether the largest value comes first.</param>
    /// <param name="order">Positions of the rows in their new order.</param>
    private SortedRows(ResultPages rows, int column, bool isDescending, int[] order)
    {
        Rows = rows;
        Column = column;
        IsDescending = isDescending;
        _order = order;
    }

    /// <inheritdoc/>
    public ColumnNames Columns => Rows.Columns;

    /// <inheritdoc/>
    public int Count => _order.Length;

    /// <inheritdoc/>
    public bool IsLocal => true;

    /// <inheritdoc/>
    public IObservable<int> Changed => Rows.Changed;

    /// <summary>Gets the rows in their original order.</summary>
    internal ResultPages Rows { get; }

    /// <summary>Gets the column that decides.</summary>
    internal int Column { get; }

    /// <summary>Gets a value indicating whether the largest value comes first.</summary>
    internal bool IsDescending { get; }

    /// <inheritdoc/>
    public object?[]? Row(int index)
    {
        lock (_gate)
        {
            if (_kept.TryGetValue(index, out var kept))
            {
                return kept;
            }
        }

        if (Rows.Find(_order[index], false) is not { } row)
        {
            return null;
        }

        lock (_gate)
        {
            if (_kept.Count == MaximumKept)
            {
                _kept.Clear();
            }

            _kept[index] = row;
        }

        return row;
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<object?[]> ScanAsync(int from, int to, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var size = Math.Clamp(BatchValues / Math.Max(1, Columns.Current.Length), 1, BatchRows);
        for (var start = from; start < to; start += size)
        {
            foreach (var row in Read(start, Math.Min(to, start + size), cancellationToken))
            {
                yield return row;
            }

            await Task.Yield();
        }
    }

    /// <summary>Sorts rows. The caller chooses the thread.</summary>
    /// <param name="rows">Rows of a finished result.</param>
    /// <param name="column">Column that decides.</param>
    /// <param name="isDescending">Whether the largest value comes first.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The sorted rows.</returns>
    internal static SortedRows Create(ResultPages rows, int column, bool isDescending, CancellationToken cancellationToken)
    {
        // Only what decides the order is kept, because the values of a million rows can be long.
        var values = new object?[rows.Count];
        var index = 0;
        foreach (var row in rows.Scan(0, values.Length, cancellationToken))
        {
            values[index] = column < row.Length ? ValueOrder.Key(row[column]) : null;
            index++;
        }

        return new(rows, column, isDescending, ValueOrder.Sort(values, isDescending, cancellationToken));
    }

    /// <summary>Finds the place of a row in the original order.</summary>
    /// <param name="index">Row in the new order.</param>
    /// <returns>Its original place.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int PlaceOf(int index) => _order[index];

    /// <summary>Finds the place of a row in the new order.</summary>
    /// <param name="place">Row in the original order.</param>
    /// <returns>Its new place.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int IndexOf(int place) => Array.IndexOf(_order, place);

    /// <summary>Reads some rows. Those that are stored near each other are read together.</summary>
    /// <param name="from">First row.</param>
    /// <param name="to">Row after the last one.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The rows in the new order.</returns>
    private object?[][] Read(int from, int to, CancellationToken cancellationToken)
    {
        var positions = _order.AsSpan(from, to - from).ToArray();
        var places = new int[positions.Length];
        for (var index = 0; index < places.Length; index++)
        {
            places[index] = index;
        }

        Array.Sort(positions, places);
        var batch = new object?[positions.Length][];
        for (var first = 0; first < positions.Length;)
        {
            var last = first;
            while (last + 1 < positions.Length && positions[last + 1] - positions[last] <= ResultPages.PageRows)
            {
                last++;
            }

            var position = positions[first];
            foreach (var row in Rows.Scan(position, positions[last] + 1, cancellationToken))
            {
                if (position == positions[first])
                {
                    batch[places[first]] = row;
                    first++;
                }

                position++;
            }
        }

        return batch;
    }
}
