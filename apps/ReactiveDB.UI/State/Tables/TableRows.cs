// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Schema;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.State.Tables;

/// <summary>The rows of one table or view with the changes that are not saved. Closing it releases every page.</summary>
internal sealed class TableRows : IAsyncDisposable
{
    /// <summary>Reason when a source has no row editor.</summary>
    private const string ReadOnlySource = "This source is open for reading only.";

    /// <summary>Source of the table.</summary>
    private readonly IDataSession _session;

    /// <summary>Rules of the columns.</summary>
    private readonly ColumnFormat[] _formats;

    /// <summary>Positions of the columns that identify a stored row, or none when its rows cannot be told apart.</summary>
    private readonly int[] _key;

    /// <summary>Completes when the rows are closed.</summary>
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Initializes a new instance of the <see cref="TableRows"/> class.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Prepared table.</param>
    /// <param name="query">First rows to show.</param>
    /// <param name="apply">Runs whatever changes the rows on the thread that uses them, or null for any thread.</param>
    private TableRows(IDataSession session, TableModel table, TableQuery query, Func<Action, Task>? apply)
    {
        var provider = (session as ProviderSession)?.Provider;
        _session = session;
        _formats = Array.ConvertAll([.. table.Columns], column => ColumnFormats.For(provider, column));
        _key = table.RowKey.Count == 0 ? [] : ChangePlan.KeyOrdinals(table, ChangePlan.Ordinals(table));
        Table = table;
        Pages = new(session.OpenReader, query, apply);
        Edits = table.ReadOnlyReason is null ? new(table, Pages, provider) : null;
    }

    /// <summary>Gets the source.</summary>
    internal IDataSession Session => _session;

    /// <summary>Gets the table, which can have a trailing column that only identifies the rows.</summary>
    internal TableModel Table { get; }

    /// <summary>Gets the stored rows.</summary>
    internal TablePages Pages { get; }

    /// <summary>Gets the changes that are not saved, or null when the rows cannot be edited.</summary>
    internal EditBuffer? Edits { get; }

    /// <summary>Gets the rows to display, including unsaved ones.</summary>
    internal IRowSource Rows => Edits is { } edits ? edits : Pages;

    /// <summary>Gets the number of columns to display.</summary>
    internal int Columns => RowIdentity.VisibleColumns(Table);

    /// <summary>Gets or sets a value indicating whether changes are being stored, so that no further one can be made.</summary>
    internal bool IsSaving { get; set; }

    /// <summary>Gets or sets the number of times that every change was stored. Afterwards, the changed rows can have other keys and places.</summary>
    internal int Saves { get; set; }

    /// <summary>Gets or sets the completion of the latest change of many rows, which has to read those that are not in memory. It never fails.</summary>
    internal Task Changing { get; set; } = Task.CompletedTask;

    /// <summary>Gets a value indicating whether a change is still reading its rows.</summary>
    internal bool IsChanging => !Changing.IsCompleted;

    /// <summary>Gets the reason why nothing can be changed now, or null.</summary>
    internal string? Busy => (IsSaving, IsChanging) switch
    {
        (true, _) => "The changes are being saved. Try again in a moment.",
        (_, true) => "The last change is still reading its rows. Try again in a moment, or undo it.",
        _ => null,
    };

    /// <summary>Gets the other tables with foreign keys to this one, which are known a moment after the rows.</summary>
    internal IReadOnlyList<TableModel> Referring { get; private set; } = [];

    /// <summary>Gets a value indicating whether stored rows can be told apart.</summary>
    internal bool HasKey => _key.Length != 0;

    /// <summary>Gets a value indicating whether every row of the table is in memory, so that a key that is not found belongs to a deleted row.</summary>
    internal bool IsComplete => Pages.IsComplete && Pages.Query is { Filters.Count: 0, Find: null or "" } && Columns == Table.Columns.Count;

    /// <summary>Gets a value indicating whether anything is not saved.</summary>
    internal bool HasChanges => Edits is { HasChanges.Value: true };

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _ = _closed.TrySetResult();
        Edits?.Dispose();
        return Pages.DisposeAsync();
    }

    /// <summary>Reads the definition of a table and starts to load its rows.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table or view.</param>
    /// <param name="arrangement">Filters and order.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <param name="apply">Runs whatever changes the rows on the thread that uses them, or null for any thread.</param>
    /// <returns>The rows, owned by the caller.</returns>
    internal static async Task<TableRows> OpenAsync(
        IDataSession session,
        CatalogItem item,
        TableArrangement arrangement,
        CancellationToken cancellationToken,
        Func<Action, Task>? apply = null)
    {
        var table = await PrepareAsync(session, item, cancellationToken).ConfigureAwait(false);
        return new(session, table, arrangement.Query(table), apply);
    }

    /// <summary>Gets the rules of a column.</summary>
    /// <param name="column">Column position.</param>
    /// <returns>The rules.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ColumnFormat Format(int column) => _formats[column];

    /// <summary>Lists the values that a column accepts.</summary>
    /// <param name="column">Column position.</param>
    /// <returns>Texts to choose from, or an empty list when any value is possible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IReadOnlyList<string> Choices(int column) => ValueChoices.For(Table, column, _formats[column]);

    /// <summary>Finds a column.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>Its position, or -1.</returns>
    internal int IndexOf(string name)
    {
        for (var column = 0; column < Columns; column++)
        {
            if (Table.Columns[column].Name == name)
            {
                return column;
            }
        }

        return -1;
    }

    /// <summary>Reports whether the rows of both are recognized by the same columns, so that a key of one can be found in the other.</summary>
    /// <param name="other">Rows of the same table with another structure.</param>
    /// <returns>Whether the names of the key columns are the same.</returns>
    internal bool HasSameKey(TableRows other)
    {
        if (_key.Length != other._key.Length)
        {
            return false;
        }

        for (var index = 0; index < _key.Length; index++)
        {
            if (Table.Columns[_key[index]].Name != other.Table.Columns[other._key[index]].Name)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the key of a stored row or the identity of a new one, which stays the same when the row gets another place.</summary>
    /// <param name="index">Place, which can be outside the rows.</param>
    /// <returns>The key, or null for a row that does not exist or is not in memory, and for a table without a key.</returns>
    internal RowKey? KeyAt(int index)
    {
        if (index >= Pages.Count)
        {
            return Edits?.KeyAt(index);
        }

        return index >= 0 && Pages.Loaded(index) is { } row ? KeyOf(row) : null;
    }

    /// <summary>Gets the key of a stored row.</summary>
    /// <param name="row">Values of the row.</param>
    /// <returns>The key, or null for a table without one.</returns>
    internal RowKey? KeyOf(object?[] row) => _key.Length != 0 ? RowKey.Of(row, _key) : null;

    /// <summary>Finds a row with unsaved changes among those in memory.</summary>
    /// <param name="edit">Unsaved state of the row.</param>
    /// <returns>Its position, or minus one when it was deleted or is not in memory.</returns>
    internal int Find(RowEdit edit) => edit.Original is null ? Edits!.Find(edit.Key, edit.Index) : Find(edit.Key, edit.Index);

    /// <summary>Finds a stored row among those in memory.</summary>
    /// <param name="key">Key of the row.</param>
    /// <param name="expected">Where it probably is.</param>
    /// <returns>Its position, or minus one when it was deleted or is not in memory.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Find(RowKey key, int expected) => Find(row => key.IsOf(row, _key), expected);

    /// <summary>Finds a row that was just stored among those in memory, also when its key was changed or chosen by the source.</summary>
    /// <param name="edit">State of the row before it was stored.</param>
    /// <param name="expected">Where it was shown.</param>
    /// <returns>Its position, or minus one when it was deleted or is not in memory.</returns>
    internal int FindStored(RowEdit edit, int expected)
    {
        if (edit.IsDeleted || edit.IsBlank)
        {
            return -1;
        }

        if (Columns == Table.Columns.Count && !Array.Exists(_key, column => edit.Current[column] is null or DefaultValue))
        {
            return Find(RowKey.Of(edit.Current, _key), expected);
        }

        if (Pages.Loaded(expected) is { } row && Holds(row, edit))
        {
            return expected;
        }

        // Another row can have the same values as a new one whose key the source chose. A stored row keeps its number in SQLite, and gets another one in PostgreSQL.
        var found = edit.Original is null ? -1 : Pages.Find(row => Holds(row, edit));
        return found >= 0 || edit.Original is null ? found : Find(edit.Key, expected);
    }

    /// <summary>Reports whether the table still has the same structure.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Whether the rows can be read again as they are.</returns>
    internal async Task<bool> IsCurrentAsync(CancellationToken cancellationToken)
    {
        var table = await PrepareAsync(_session, Table.Item, cancellationToken).ConfigureAwait(false);
        return table.ReadOnlyReason == Table.ReadOnlyReason
            && table.Columns.SequenceEqual(Table.Columns)
            && table.RowKey.SequenceEqual(Table.RowKey, StringComparer.Ordinal)
            && table.ForeignKeys.Count == Table.ForeignKeys.Count;
    }

    /// <summary>Finds the tables whose rows can refer to rows of this one. It needs further reads of the catalog, so it runs after the rows were requested.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the search.</returns>
    internal async Task FindReferringAsync(CancellationToken cancellationToken)
    {
        if (_session.Catalog is { } catalog)
        {
            Referring = await Task.Run(() => ReadReferringAsync(catalog, Table.Item, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Waits until the visible rows arrived or failed.</summary>
    /// <returns>Completion of the present reads, or of the rows when they are closed first.</returns>
    internal async Task SettleAsync()
    {
        var settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = Pages.Status.Subscribe(status =>
        {
            if (!status.IsLoading)
            {
                _ = settled.TrySetResult();
            }
        });
        _ = await Task.WhenAny(settled.Task, _closed.Task).ConfigureAwait(false);
    }

    /// <summary>Stores every change in one transaction, or none.</summary>
    /// <param name="cancellationToken">Undoes the changes.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="InvalidOperationException">A value cannot be saved.</exception>
    /// <exception cref="RowChangeException">The source refused a change.</exception>
    internal async Task<ApplyOutcome> SaveAsync(CancellationToken cancellationToken) =>
        await _session.Editor!.ApplyAsync(Table, Edits!.Changes(), cancellationToken).ConfigureAwait(false);

    /// <summary>Writes the statements that store the changes.</summary>
    /// <returns>A readable script.</returns>
    /// <exception cref="InvalidOperationException">A value cannot be saved.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Preview() => _session.Editor!.Preview(Table, Edits!.Changes());

    /// <summary>Reads the tables with foreign keys to a table.</summary>
    /// <param name="catalog">Catalog.</param>
    /// <param name="item">Table.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The definitions of other tables.</returns>
    private static async Task<List<TableModel>> ReadReferringAsync(ISchemaCatalog catalog, CatalogItem item, CancellationToken cancellationToken)
    {
        var names = new HashSet<(string? Schema, string Name)> { (item.Schema, item.Name) };
        var tables = new List<TableModel>();
        foreach (var dependent in await catalog.DependentsAsync(item, cancellationToken).ConfigureAwait(false) ?? [])
        {
            var other = dependent.Item;
            if (dependent.Kind is DependencyKind.ForeignKey && other.IsRelation && names.Add((other.Schema, other.Name)))
            {
                tables.Add(await catalog.DescribeAsync(other, cancellationToken).ConfigureAwait(false));
            }
        }

        return tables;
    }

    /// <summary>Reads the definition of a table and finds out how its rows are recognized.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table or view.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The prepared table.</returns>
    private static async Task<TableModel> PrepareAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        // Some sources read their catalog before the first wait.
        var table = await Task.Run(() => session.DescribeAsync(item, cancellationToken).AsTask(), cancellationToken).ConfigureAwait(false);
        return session.Editor is { } editor ? editor.Prepare(table) : table with { ReadOnlyReason = table.ReadOnlyReason ?? ReadOnlySource };
    }

    /// <summary>Finds a stored row among those in memory.</summary>
    /// <param name="matches">Recognizes the row.</param>
    /// <param name="expected">Where it probably is.</param>
    /// <returns>Its position, or minus one.</returns>
    private int Find(Predicate<object?[]> matches, int expected) => Pages.Loaded(expected) is { } row && matches(row) ? expected : Pages.Find(matches);

    /// <summary>Compares a stored row with the state from which it was stored. Values that the source chose do not count.</summary>
    /// <param name="row">Stored values.</param>
    /// <param name="edit">State before it was stored.</param>
    /// <returns>Whether every visible value is the same.</returns>
    private bool Holds(object?[] row, RowEdit edit)
    {
        for (var column = 0; column < Columns; column++)
        {
            var value = edit.Current[column];
            var isChosen = value is DefaultValue || (value is null && Array.IndexOf(_key, column) >= 0);
            if (!isChosen && !ValueComparer.Same(ValueComparer.At(row, column), value))
            {
                return false;
            }
        }

        return true;
    }
}
