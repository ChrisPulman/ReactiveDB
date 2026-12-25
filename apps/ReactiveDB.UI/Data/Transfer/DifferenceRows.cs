// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Results;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Differences of the chosen kinds as rows of a grid or a file.</summary>
/// <param name="store">All differences.</param>
/// <param name="kinds">Shown kinds.</param>
/// <param name="isWide">Whether the values of both sides have columns of their own, which suits files. Otherwise a changed cell shows both values.</param>
internal sealed class DifferenceRows(DifferenceStore store, DifferenceKinds kinds, bool isWide) : IRowSource
{
    /// <summary>Rows kept for a grid, which asks for the same ones in every frame. A power of two.</summary>
    private const int CachedRows = 256;

    /// <summary>Protects the positions and the cache.</summary>
    private readonly Lock _gate = new();

    /// <summary>Positions of the shown differences.</summary>
    private readonly List<int> _positions = [];

    /// <summary>Latest rows with their positions.</summary>
    private readonly (int Index, DifferenceRow? Row)[] _cache = new (int Index, DifferenceRow? Row)[CachedRows];

    /// <summary>Columns of the comparison that are shown.</summary>
    private readonly CompareColumn[] _columns = Array.FindAll(store.Comparer.Columns, column => Contains(store.Plan.Columns, column.Name) || Contains(store.Plan.Key, column.Name));

    /// <summary>Differences that were examined.</summary>
    private int _examined;

    /// <inheritdoc/>
    public ColumnNames Columns => field ??= CreateNames();

    /// <inheritdoc/>
    public int Count
    {
        get
        {
            if (kinds is DifferenceKinds.All)
            {
                return store.Count;
            }

            lock (_gate)
            {
                Examine(store.Count);
                return _positions.Count;
            }
        }
    }

    /// <inheritdoc/>
    public bool IsLocal => true;

    /// <inheritdoc/>
    public IObservable<int>? Changed => store.Rows.Changed is { } changed ? changed.Select(static _ => IRowSource.Everything) : null;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object?[]? Row(int index) => Find(index)?.Cells;

    /// <summary>Names the kind of a difference.</summary>
    /// <param name="kind">Kind.</param>
    /// <returns>Text for the first column.</returns>
    internal static string Text(DifferenceKind kind) => kind switch
    {
        DifferenceKind.Removed => "Only left",
        DifferenceKind.Added => "Only right",
        _ => "Changed",
    };

    /// <summary>Gets the kind of a shown difference.</summary>
    /// <param name="index">Shown position.</param>
    /// <returns>Kind.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal DifferenceKind Kind(int index) => store.Kind(Position(index));

    /// <summary>Gets a shown difference, or null while it is loaded.</summary>
    /// <param name="index">Shown position.</param>
    /// <returns>Row with its marks.</returns>
    internal DifferenceRow? Find(int index)
    {
        var slot = index & (CachedRows - 1);
        lock (_gate)
        {
            if (_cache[slot] is { Row: { } known } entry && entry.Index == index)
            {
                return known;
            }
        }

        var position = Position(index);
        if (store.Rows.Row(position) is not { } stored)
        {
            return null;
        }

        var row = Create(store.Restore(position, stored));
        lock (_gate)
        {
            _cache[slot] = (index, row);
        }

        return row;
    }

    /// <summary>Reads differences for a script or a change.</summary>
    /// <param name="from">First shown position.</param>
    /// <param name="to">Position after the last one.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Differences.</returns>
    internal async Task<List<RowDifference>> ReadAsync(int from, int to, CancellationToken cancellationToken)
    {
        if (from >= to)
        {
            return [];
        }

        var found = new List<RowDifference>(to - from);
        var position = Position(from);
        await foreach (var row in store.Rows.ScanAsync(position, Position(to - 1) + 1, cancellationToken).ConfigureAwait(false))
        {
            if ((kinds & Flag(store.Kind(position))) != 0)
            {
                found.Add(store.Restore(position, row));
            }

            position++;
        }

        return found;
    }

    /// <summary>Gets the flag of a kind.</summary>
    /// <param name="kind">Kind.</param>
    /// <returns>Flag.</returns>
    private static DifferenceKinds Flag(DifferenceKind kind) => kind switch
    {
        DifferenceKind.Removed => DifferenceKinds.Left,
        DifferenceKind.Added => DifferenceKinds.Right,
        _ => DifferenceKinds.Changed,
    };

    /// <summary>Shortens a value for a cell with two values.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Text that tells a missing value from an empty text.</returns>
    private static string Shown(object? value) => value switch
    {
        null => "null",
        string { Length: 0 } => "(empty)",
        _ => CellText.Preview(value),
    };

    /// <summary>Searches for a name without regard to case.</summary>
    /// <param name="names">Names.</param>
    /// <param name="name">Wanted name.</param>
    /// <returns>Whether it is there.</returns>
    private static bool Contains(IReadOnlyList<string> names, string name)
    {
        foreach (var candidate in names)
        {
            if (candidate.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds the positions of new differences. The caller holds the lock.</summary>
    /// <param name="count">Number of all differences.</param>
    private void Examine(int count)
    {
        for (; _examined < count; _examined++)
        {
            if ((kinds & Flag(store.Kind(_examined))) != 0)
            {
                _positions.Add(_examined);
            }
        }
    }

    /// <summary>Finds the stored position of a shown difference.</summary>
    /// <param name="index">Shown position.</param>
    /// <returns>Stored position.</returns>
    private int Position(int index)
    {
        if (kinds is DifferenceKinds.All)
        {
            return index;
        }

        lock (_gate)
        {
            return _positions[index];
        }
    }

    /// <summary>Names the columns.</summary>
    /// <returns>Names.</returns>
    private ColumnNames CreateNames()
    {
        var names = new List<string>(_columns.Length + 1) { "Difference" };
        foreach (var column in _columns)
        {
            if (isWide && !Contains(store.Plan.Key, column.Name))
            {
                names.Add($"{column.Name} (left)");
                names.Add($"{column.Name} (right)");
            }
            else
            {
                names.Add(column.Name);
            }
        }

        var columns = new ColumnNames();
        columns.Set([.. names]);
        return columns;
    }

    /// <summary>Arranges the values of a difference.</summary>
    /// <param name="difference">Difference.</param>
    /// <returns>Row.</returns>
    private DifferenceRow Create(RowDifference difference)
    {
        var cells = new List<object?>(Columns.Current.Length) { Text(difference.Kind) };
        var changed = difference.Kind is DifferenceKind.Changed ? new bool[Columns.Current.Length] : null;
        foreach (var column in _columns)
        {
            var (left, right) = (difference.Left?[column.Left], difference.Right?[column.Right]);
            if (isWide && !Contains(store.Plan.Key, column.Name))
            {
                cells.Add(left);
                cells.Add(right);
            }
            else if (changed is not null && !column.AreEqual(difference.Left!, difference.Right!))
            {
                changed[cells.Count] = true;
                cells.Add($"{Shown(left)} → {Shown(right)}");
            }
            else
            {
                cells.Add(left ?? right);
            }
        }

        return new([.. cells], changed);
    }
}
