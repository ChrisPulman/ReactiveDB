// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Schema;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>
/// Compares two relations of any sources row by row. Both are read once in the order of their key, so memory does not depend on their size.
/// The order is explicit in both queries and checked while reading, so a source that orders keys in another way causes an error instead of wrong differences.
/// </summary>
internal sealed class RowComparer : IDisposable
{
    /// <summary>Rows between two progress reports.</summary>
    private const int ReportRows = 5000;

    /// <summary>Types that fill text with spaces.</summary>
    private static readonly string[] PaddedTypes = ["CHAR", "CHARACTER", "BPCHAR", "NCHAR"];

    /// <summary>Left relation.</summary>
    private readonly CompareSide _left;

    /// <summary>Right relation.</summary>
    private readonly CompareSide _right;

    /// <summary>Columns that identify a row.</summary>
    private readonly CompareColumn[] _key;

    /// <summary>Guards the signal while it is closed.</summary>
    private readonly Lock _gate = new();

    /// <summary>Whether the signal is closed.</summary>
    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="RowComparer"/> class.</summary>
    /// <param name="left">Left relation, which is the earlier or the wanted one.</param>
    /// <param name="right">Right relation.</param>
    /// <param name="key">Columns that identify a row, or null for the key of either table.</param>
    /// <exception cref="InvalidOperationException">No key was found in both relations.</exception>
    internal RowComparer(CompareSide left, CompareSide right, IReadOnlyList<string>? key = null)
    {
        _left = left;
        _right = right;
        Columns = Match(left, right);
        Key = key ?? DefaultKey(left.Table, right.Table);
        if (Key.Count == 0)
        {
            throw new InvalidOperationException("Neither relation has a key. Choose the columns that identify a row.");
        }

        _key = new CompareColumn[Key.Count];
        for (var index = 0; index < _key.Length; index++)
        {
            _key[index] = Array.Find(Columns, column => column.Name.Equals(Key[index], StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"Only one of the relations has the key column '{Key[index]}'.");
        }
    }

    /// <summary>Gets the columns that both relations have.</summary>
    internal CompareColumn[] Columns { get; }

    /// <summary>Gets the columns that identify a row.</summary>
    internal IReadOnlyList<string> Key { get; }

    /// <summary>Gets the numbers of rows and differences, reported while the rows are read.</summary>
    internal StateSignal<CompareCounts> Counts { get; } = new(default);

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            _isClosed = true;
            Counts.Dispose();
        }
    }

    /// <summary>Lists the columns of one relation that the other one lacks, without the row number that the interface does not show.</summary>
    /// <param name="fromLeft">Whether to list columns of the left relation.</param>
    /// <returns>Their names.</returns>
    internal IReadOnlyList<string> Unmatched(bool fromLeft)
    {
        var names = new List<string>();
        var table = fromLeft ? _left.Table : _right.Table;
        for (var index = 0; index < table.Columns.Count; index++)
        {
            if (!RowIdentity.IsHidden(table.Columns[index]) && !Array.Exists(Columns, column => (fromLeft ? column.Left : column.Right) == index))
            {
                names.Add(table.Columns[index].Name);
            }
        }

        return names;
    }

    /// <summary>Streams the differences in the order of the key. The rows are read on worker threads.</summary>
    /// <param name="cancellationToken">Stops both queries.</param>
    /// <returns>Added, removed and changed rows.</returns>
    /// <exception cref="InvalidOperationException">The rows cannot be compared by the key.</exception>
    internal async IAsyncEnumerable<RowDifference> CompareAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await LeaveAsync();
        await using var left = Open(_left, static column => column.Left, static (column, value) => column.LeftKey(value), cancellationToken);
        await using var right = Open(_right, static column => column.Right, static (column, value) => column.RightKey(value), cancellationToken);
        var counts = default(CompareCounts);
        var reported = 0L;
        _ = await left.MoveNextAsync().ConfigureAwait(false);
        _ = await right.MoveNextAsync().ConfigureAwait(false);
        CheckKinds(left, right);
        while (left.Row is not null || right.Row is not null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var order = Order(left, right);
            if (Difference(order, left.Row, right.Row) is { } difference)
            {
                counts = counts.Add(difference.Kind);
                yield return difference;
                await LeaveAsync();
            }

            _ = order <= 0 && await left.MoveNextAsync().ConfigureAwait(false);
            _ = order >= 0 && await right.MoveNextAsync().ConfigureAwait(false);
            if (left.Count + right.Count - reported < ReportRows)
            {
                continue;
            }

            reported = left.Count + right.Count;
            Report(counts with { Left = left.Count, Right = right.Count });
        }

        Report(counts with { Left = left.Count, Right = right.Count });
    }

    /// <summary>Matches columns by exact name, otherwise by name without regard to case.</summary>
    /// <param name="left">Left relation.</param>
    /// <param name="right">Right relation.</param>
    /// <returns>Columns in the order of the left relation.</returns>
    private static CompareColumn[] Match(CompareSide left, CompareSide right)
    {
        var columns = new List<CompareColumn>();
        for (var index = 0; index < left.Table.Columns.Count; index++)
        {
            var column = left.Table.Columns[index];
            var other = Find(right.Table.Columns, column.Name);
            if (other < 0)
            {
                continue;
            }

            // The spaces matter when both relations store them in the same way, for example when a change is undone.
            var match = right.Table.Columns[other];
            var isAlike = ReferenceEquals(left.Provider, right.Provider) && column.Type == match.Type;
            columns.Add(new(
                column.Name,
                index,
                other,
                ColumnFormats.For(left.Provider, column.Type),
                ColumnFormats.For(right.Provider, match.Type),
                !isAlike && (IsPadded(column.Type) || IsPadded(match.Type))));
        }

        return [.. columns];
    }

    /// <summary>Finds a column.</summary>
    /// <param name="columns">Columns.</param>
    /// <param name="name">Name.</param>
    /// <returns>The position, or minus one.</returns>
    private static int Find(IReadOnlyList<ColumnModel> columns, string name)
    {
        var found = -1;
        for (var index = 0; index < columns.Count; index++)
        {
            if (columns[index].Name == name)
            {
                return index;
            }

            found = found < 0 && columns[index].Name.Equals(name, StringComparison.OrdinalIgnoreCase) ? index : found;
        }

        return found;
    }

    /// <summary>Reports whether a type fills text with spaces.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Whether the length of values is fixed.</returns>
    private static bool IsPadded(string type) => Array.IndexOf(PaddedTypes, DeclaredType.Parse(type).Name) >= 0;

    /// <summary>Selects the key of the tables.</summary>
    /// <param name="left">Left table.</param>
    /// <param name="right">Right table.</param>
    /// <returns>Column names, or an empty list.</returns>
    private static IReadOnlyList<string> DefaultKey(TableModel left, TableModel right) => left.RowKey.Count == 0 ? right.RowKey : left.RowKey;

    /// <summary>Continues on a worker thread when the caller is the interface, because some drivers read on the calling thread.</summary>
    /// <returns>Completion of the change.</returns>
    private static async ValueTask LeaveAsync()
    {
        if (SynchronizationContext.Current is not null)
        {
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        }
    }

    /// <summary>Orders the current rows of both sides. A side without more rows comes last.</summary>
    /// <param name="left">Left rows.</param>
    /// <param name="right">Right rows.</param>
    /// <returns>A negative number when the left row comes first, zero for the same key, or a positive number.</returns>
    private static int Order(KeyedRows left, KeyedRows right) => (left.Row, right.Row) switch
    {
        (null, _) => 1,
        (_, null) => -1,
        _ => KeyedRows.Compare(left.Key, right.Key),
    };

    /// <summary>Checks that both keys can be compared.</summary>
    /// <param name="left">Left rows.</param>
    /// <param name="right">Right rows.</param>
    /// <exception cref="InvalidOperationException">A key column has different kinds of values.</exception>
    private void CheckKinds(KeyedRows left, KeyedRows right)
    {
        for (var index = 0; index < _key.Length && left.Row is not null && right.Row is not null; index++)
        {
            if (!KeyValue.Fit(left.Key[index], right.Key[index]))
            {
                throw new InvalidOperationException(
                    $"'{_key[index].Name}' has another type in {_left.Label} than in {_right.Label}, so the rows have no common order. Convert the column in a view and compare that view.");
            }
        }
    }

    /// <summary>Compares the current rows.</summary>
    /// <param name="order">Order of their keys.</param>
    /// <param name="left">Left row, or null.</param>
    /// <param name="right">Right row, or null.</param>
    /// <returns>The difference, or null for equal rows.</returns>
    private RowDifference? Difference(int order, object?[]? left, object?[]? right)
    {
        if (order != 0)
        {
            return order < 0 ? new(DifferenceKind.Removed, left, null, []) : new(DifferenceKind.Added, null, right, []);
        }

        List<int>? changed = null;
        for (var index = 0; index < Columns.Length; index++)
        {
            if (!Columns[index].AreEqual(left!, right!))
            {
                (changed ??= []).Add(index);
            }
        }

        return changed is null ? null : new(DifferenceKind.Changed, left, right, changed);
    }

    /// <summary>Starts reading one side.</summary>
    /// <param name="side">Relation.</param>
    /// <param name="position">Gets the position of a key column.</param>
    /// <param name="convert">Prepares a key value.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The rows.</returns>
    private KeyedRows Open(CompareSide side, Func<CompareColumn, int> position, Func<CompareColumn, object, object> convert, CancellationToken cancellationToken)
    {
        var columns = Array.ConvertAll(_key, column => side.Table.Columns[position(column)]);
        var rows = side.Rows(columns, cancellationToken).GetAsyncEnumerator(cancellationToken);
        return new(side, Key, row => Array.ConvertAll(_key, column => row[position(column)] is { } value ? convert(column, value) : null), rows);
    }

    /// <summary>Publishes the numbers.</summary>
    /// <param name="counts">Numbers.</param>
    private void Report(in CompareCounts counts)
    {
        lock (_gate)
        {
            if (!_isClosed)
            {
                Counts.Value = counts;
            }
        }
    }
}
