// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>
/// Remembers the state of a ReactiveDB database before each change made by this application, so that the change can be undone.
/// A kept state holds the old versions of the changed rows in memory, so only a few recent ones are kept, and only for some time.
/// </summary>
internal sealed class UndoLog : IDisposable
{
    /// <summary>Largest number of kept changes.</summary>
    internal const int MaximumEntries = 10;

    /// <summary>Reason when another change was committed before the state after this one could be kept.</summary>
    private const string OverlapRefusal = "Something else changed the database at the same moment, so this change can no longer be told apart.";

    /// <summary>Columns of the database, with everything that decides how a value is read.</summary>
    private const string ColumnsSql = "SELECT schema_name, table_name, column_name, data_type FROM reactivedb_columns() ORDER BY schema_name, table_name, column_index";

    /// <summary>Time after which a change can no longer be undone.</summary>
    private static readonly TimeSpan _maximumAge = TimeSpan.FromMinutes(30);

    /// <summary>Guards the entries.</summary>
    private readonly Lock _gate = new();

    /// <summary>Keeps published lists in order. It is separate, so that a subscriber never waits while the entries are locked.</summary>
    private readonly Lock _announcing = new();

    /// <summary>Gets the current state of the database.</summary>
    private readonly Func<DatabaseSnapshot> _current;

    /// <summary>Runs one transaction.</summary>
    private readonly Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> _write;

    /// <summary>Restores rows.</summary>
    private readonly SnapshotRestore _restore;

    /// <summary>Provides the time.</summary>
    private readonly TimeProvider _time;

    /// <summary>Releases old entries.</summary>
    private readonly ITimer _timer;

    /// <summary>Kept changes, newest first.</summary>
    private readonly List<UndoEntry> _entries = [];

    /// <summary>Whether the log is closed.</summary>
    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="UndoLog"/> class.</summary>
    /// <param name="current">Gets the current state of the database.</param>
    /// <param name="write">Runs one transaction while no other writer of the session runs, and returns the committed version.</param>
    /// <param name="dialect">Writes names and literals.</param>
    /// <param name="time">Provides the time.</param>
    internal UndoLog(
        Func<DatabaseSnapshot> current,
        Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write,
        ISqlDialect dialect,
        TimeProvider time)
    {
        _current = current;
        _write = write;
        _restore = new(dialect);
        _time = time;
        _timer = time.CreateTimer(_ => Expire(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Gets the changes that are still known, newest first. A change that cannot be undone tells why.</summary>
    internal StateSignal<IReadOnlyList<UndoEntry>> Entries { get; } = new([]);

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_isClosed)
            {
                return;
            }

            _isClosed = true;
            _entries.Clear();
        }

        _timer.Dispose();
        lock (_announcing)
        {
            Entries.Dispose();
        }
    }

    /// <summary>Runs one transaction and remembers the state before it. Row editors can use it in place of the write function of the session.</summary>
    /// <param name="description">What is done, for example "Edit 3 rows of items".</param>
    /// <param name="tables">Tables that can change.</param>
    /// <param name="action">Changes to stage. It runs again when another writer commits first.</param>
    /// <param name="cancellationToken">Undoes the changes.</param>
    /// <returns>The committed version.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<long> WriteAsync(
        string description,
        IReadOnlyList<TableModel> tables,
        Func<DatabaseTransaction, CancellationToken, ValueTask> action,
        CancellationToken cancellationToken) => WriteAsync(description, tables, false, action, cancellationToken);

    /// <summary>Runs work that commits its own transactions, for example an import, and remembers the state before it. No other writer of the session can run meanwhile.</summary>
    /// <param name="description">What is done.</param>
    /// <param name="tables">Tables that can change.</param>
    /// <param name="action">Work.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the work. Changes committed before a failure can be undone too.</returns>
    internal async ValueTask TrackAsync(string description, IReadOnlyList<TableModel> tables, Func<CancellationToken, ValueTask> action, CancellationToken cancellationToken)
    {
        var before = _current();
        try
        {
            await action(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Record(description, tables, false, before, _current(), Overlaps(tables, before.Version) ? OverlapRefusal : null);
        }
    }

    /// <summary>Returns the rows that a change touched to their earlier values, unless any of them was changed again.</summary>
    /// <param name="entry">Change.</param>
    /// <param name="cancellationToken">Stops the work, which then changes nothing.</param>
    /// <returns>The number of restored rows, or the rows that were changed again.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<UndoOutcome> UndoAsync(UndoEntry entry, CancellationToken cancellationToken) => UndoAsync(entry, UndoConflictPolicy.Report, cancellationToken);

    /// <summary>Returns the rows that a change touched to their earlier values. The undo is remembered too, so that it can be undone.</summary>
    /// <param name="entry">Change.</param>
    /// <param name="policy">What happens to rows that were changed again.</param>
    /// <param name="cancellationToken">Stops the work, which then changes nothing.</param>
    /// <returns>The number of restored rows, or the rows that were changed again.</returns>
    /// <exception cref="InvalidOperationException">The change can no longer be undone.</exception>
    /// <exception cref="RowChangeException">A constraint refuses an earlier row.</exception>
    internal async ValueTask<UndoOutcome> UndoAsync(UndoEntry entry, UndoConflictPolicy policy, CancellationToken cancellationToken)
    {
        if (entry is not { Refusal: null, Before: { } before, After: { } after } || !IsKept(entry))
        {
            throw new InvalidOperationException(entry.Refusal ?? "This change is too old to undo.");
        }

        try
        {
            return await Task.Run(() => RestoreAsync(entry, (before, after), policy, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (UndoConflictException conflict)
        {
            return new(0, conflict.Conflicts);
        }
    }

    /// <summary>Lists the columns of tables.</summary>
    /// <param name="snapshot">State.</param>
    /// <param name="tables">Tables.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Text that differs when the structure differs.</returns>
    private static async ValueTask<string> StructureAsync(DatabaseSnapshot snapshot, IReadOnlyList<TableModel> tables, CancellationToken cancellationToken)
    {
        var lines = new List<string>();
        await foreach (var row in snapshot.QuerySql(ColumnsSql, cancellationToken).ConfigureAwait(false))
        {
            foreach (var table in tables)
            {
                if (Equals(row["table_name"], table.Item.Name) && (table.Item.Schema is null || Equals(row["schema_name"], table.Item.Schema)))
                {
                    lines.Add(string.Join('\t', row.Values));
                }
            }
        }

        return string.Join('\n', lines);
    }

    /// <summary>Explains why a change cannot be undone.</summary>
    /// <param name="tables">Tables that it could change.</param>
    /// <returns>The reason, or null.</returns>
    private static string? Refuse(IReadOnlyList<TableModel> tables)
    {
        foreach (var table in tables)
        {
            if (table.RowKey.Count == 0)
            {
                return $"{table.Item.Name} has no primary key, so its earlier rows cannot be found again.";
            }
        }

        return tables.Count == 0 ? "The changed tables are not known." : null;
    }

    /// <summary>Avoids a negative wait.</summary>
    /// <param name="wait">Time until an entry is too old.</param>
    /// <returns>The wait.</returns>
    private static TimeSpan Later(TimeSpan wait) => wait < TimeSpan.Zero ? TimeSpan.Zero : wait;

    /// <summary>Restores rows.</summary>
    /// <param name="entry">Change to undo.</param>
    /// <param name="states">States before and after it.</param>
    /// <param name="policy">What happens to rows that were changed again.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="InvalidOperationException">The structure of a table is different.</exception>
    private async Task<UndoOutcome> RestoreAsync(UndoEntry entry, (DatabaseSnapshot Before, DatabaseSnapshot After) states, UndoConflictPolicy policy, CancellationToken cancellationToken)
    {
        var (before, after) = states;
        var structure = await StructureAsync(before, entry.Tables, cancellationToken).ConfigureAwait(false);
        if (structure != await StructureAsync(after, entry.Tables, cancellationToken).ConfigureAwait(false)
            || structure != await StructureAsync(_current(), entry.Tables, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("The columns of a table were changed since then, so its earlier rows no longer fit.");
        }

        var changes = await _restore.FindAsync(before, after, entry.Tables, cancellationToken).ConfigureAwait(false);
        long restored = 0;
        if (changes.Count != 0)
        {
            _ = await WriteAsync(
                entry.Description,
                entry.Tables,
                !entry.IsUndo,
                async (transaction, token) => restored = await _restore.ApplyAsync(transaction, changes, policy, token).ConfigureAwait(false),
                cancellationToken).ConfigureAwait(false);
        }

        lock (_gate)
        {
            _ = _entries.RemoveAll(candidate => ReferenceEquals(candidate, entry));
        }

        Publish();
        return new(restored, []);
    }

    /// <summary>Runs one transaction and remembers the state before it.</summary>
    /// <param name="description">What is done.</param>
    /// <param name="tables">Tables that can change.</param>
    /// <param name="isUndo">Whether the transaction undoes another one.</param>
    /// <param name="action">Changes to stage.</param>
    /// <param name="cancellationToken">Undoes the changes.</param>
    /// <returns>The committed version.</returns>
    private async ValueTask<long> WriteAsync(
        string description,
        IReadOnlyList<TableModel> tables,
        bool isUndo,
        Func<DatabaseTransaction, CancellationToken, ValueTask> action,
        CancellationToken cancellationToken)
    {
        DatabaseSnapshot? before = null;
        var version = await _write(
            (transaction, token) =>
            {
                before = transaction.Basis;
                return action(transaction, token);
            },
            cancellationToken).ConfigureAwait(false);
        var after = _current();
        Record(description, tables, isUndo, before!, after, after.Version == version ? null : OverlapRefusal);
        return version;
    }

    /// <summary>Adds an entry and releases the oldest one when there are too many.</summary>
    /// <param name="description">What was done.</param>
    /// <param name="tables">Tables that could change.</param>
    /// <param name="isUndo">Whether the change undid another one.</param>
    /// <param name="before">State before the change.</param>
    /// <param name="after">State after the change.</param>
    /// <param name="refusal">Why it cannot be undone, or null.</param>
    private void Record(string description, IReadOnlyList<TableModel> tables, bool isUndo, DatabaseSnapshot before, DatabaseSnapshot after, string? refusal)
    {
        if (before.Version == after.Version)
        {
            return;
        }

        var reason = refusal ?? Refuse(tables);
        lock (_gate)
        {
            if (_isClosed)
            {
                return;
            }

            _entries.Insert(0, new(description, _time.GetUtcNow(), tables, isUndo, reason) { Before = reason is null ? before : null, After = reason is null ? after : null, Version = after.Version });
            if (_entries.Count > MaximumEntries)
            {
                _entries.RemoveAt(MaximumEntries);
            }
        }

        Publish();
    }

    /// <summary>Reports whether something else that was recorded since a version could have changed the same tables. An undo of the longer operation would remove its changes as well.</summary>
    /// <param name="tables">Tables of the longer operation.</param>
    /// <param name="version">Version when it started.</param>
    /// <returns>Whether the changes can no longer be told apart.</returns>
    private bool Overlaps(IReadOnlyList<TableModel> tables, long version)
    {
        lock (_gate)
        {
            return _entries.Exists(entry => entry.Version > version && entry.Touches(tables));
        }
    }

    /// <summary>Reports whether an entry is still in the list.</summary>
    /// <param name="entry">Entry.</param>
    /// <returns>Whether its states are kept.</returns>
    private bool IsKept(UndoEntry entry)
    {
        lock (_gate)
        {
            return _entries.Exists(candidate => ReferenceEquals(candidate, entry));
        }
    }

    /// <summary>Releases entries that are too old.</summary>
    private void Expire()
    {
        var limit = _time.GetUtcNow() - _maximumAge;
        lock (_gate)
        {
            _ = _entries.RemoveAll(entry => entry.Time <= limit);
        }

        Publish();
    }

    /// <summary>Publishes the entries and plans the release of the oldest one.</summary>
    private void Publish()
    {
        lock (_announcing)
        {
            UndoEntry[] entries;
            lock (_gate)
            {
                if (_isClosed)
                {
                    return;
                }

                entries = [.. _entries];
                _ = _timer.Change(entries is [.., var oldest] ? Later(oldest.Time + _maximumAge - _time.GetUtcNow()) : Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            }

            Entries.Value = entries;
        }
    }
}
