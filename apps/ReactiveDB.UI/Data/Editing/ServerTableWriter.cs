// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Runtime.ExceptionServices;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>
/// Stores planned changes of one table of a relational source inside its transaction. The changes first run in their usual order.
/// When the source refuses one, they run again one by one, and a change that needs another one first waits for it.
/// </summary>
internal sealed class ServerTableWriter
{
    /// <summary>Positions of the new rows by the position of their change.</summary>
    private readonly Dictionary<int, int> _inserts = [];

    /// <summary>Transaction that receives the statements.</summary>
    private readonly RelationalSession _session;

    /// <summary>Writes statements.</summary>
    private readonly ServerStatements _statements;

    /// <summary>Changes to store.</summary>
    private readonly ChangePlan _plan;

    /// <summary>Reads one value, or null to use the driver.</summary>
    private readonly Func<IDataRecord, int, object?>? _cell;

    /// <summary>Whether an affected row count can include rows that triggers change.</summary>
    private readonly bool _countsTriggers;

    /// <summary>Change that runs now, or null while several run together.</summary>
    private PlannedChange? _current;

    /// <summary>Initializes a new instance of the <see cref="ServerTableWriter"/> class.</summary>
    /// <param name="session">Transaction.</param>
    /// <param name="provider">Relational adapter.</param>
    /// <param name="statements">Writes statements.</param>
    /// <param name="plan">Changes.</param>
    /// <param name="cell">Reads one value, or null to use the driver.</param>
    internal ServerTableWriter(RelationalSession session, ProviderDialect provider, ServerStatements statements, ChangePlan plan, Func<IDataRecord, int, object?>? cell)
    {
        _session = session;
        _statements = statements;
        _plan = plan;
        _cell = cell;
        _countsTriggers = ReferenceEquals(provider, ProviderDialect.SqlServer);
        InsertedKeys = new object?[]?[plan.Inserts.Count];
        for (var index = 0; index < plan.Inserts.Count; index++)
        {
            _inserts.Add(plan.Inserts[index].Index, index);
        }
    }

    /// <summary>Gets the stored keys of new rows, or null for a key that the source did not return.</summary>
    internal object?[]?[] InsertedKeys { get; }

    /// <summary>Stores every change.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The number of stored changes.</returns>
    /// <exception cref="RowChangeException">The source refuses a change.</exception>
    internal async Task<long> ApplyAsync(CancellationToken cancellationToken)
    {
        var updates = _plan.Updates.FindAll(static change => change.Values.Length != 0);
        List<PlannedChange> changes = [.. _plan.Deletes, .. updates, .. _plan.Inserts];
        var fault = await TryAsync((session, token) => RunTogetherAsync(session, updates, token), cancellationToken).ConfigureAwait(false);
        if (fault is null)
        {
            return changes.Count;
        }

        var waiting = changes;
        var vacated = new HashSet<PlannedChange>();
        while (waiting.Count != 0)
        {
            var (left, error) = await PassAsync(waiting, cancellationToken).ConfigureAwait(false);
            if (error is not null && left.Count == waiting.Count && !await VacateAsync(left, vacated, cancellationToken).ConfigureAwait(false))
            {
                throw Stuck(left, error);
            }

            // Rows that move to the place of the next row wait for each other from the last one to the first one.
            left.Reverse();
            waiting = left;
        }

        return changes.Count;
    }

    /// <summary>Checks the number of rows that a statement changed.</summary>
    /// <param name="affected">Affected rows, or a negative number when the source does not count.</param>
    /// <param name="expected">Rows that exist.</param>
    /// <param name="change">Change.</param>
    /// <exception cref="RowChangeException">The number is different.</exception>
    private void Verify(int affected, int expected, PlannedChange change)
    {
        if (affected < 0 || affected == expected || (_countsTriggers && affected > expected))
        {
            return;
        }

        var message = affected < expected
            ? "The source accepted this change but did not store it. A trigger or an access rule may prevent it."
            : "This change would affect several rows, because the key is not unique.";
        throw new RowChangeException(message) { Index = change.Index };
    }

    /// <summary>Explains changes that no order can store.</summary>
    /// <param name="changes">Changes that wait for each other.</param>
    /// <param name="error">Refusal of the first one.</param>
    /// <returns>The exception.</returns>
    private RowChangeException Stuck(List<PlannedChange> changes, Exception error)
    {
        var fault = ServerErrors.Classify(error);
        var refused = ServerErrors.Explain(error, fault, _plan.Table, changes[0]);
        return fault is not ServerFault.Duplicate || changes.Count == 1
            ? refused
            : new($"{refused.Message} To exchange values between rows, save one of them with another value first.", error) { Index = refused.Index, Column = refused.Column };
    }

    /// <summary>Runs work that is undone when the source refuses it.</summary>
    /// <param name="work">Statements.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The refusal, or null after success.</returns>
    private async Task<Exception?> TryAsync(Func<RelationalSession, CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        try
        {
            await _session.SavepointAsync(work, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (AggregateException broken)
        {
            // The source ended the transaction itself, for example to resolve a deadlock. SQL Server also does so when it cannot convert a value.
            var error = broken.InnerExceptions[0];
            if (_current is { } change && ServerErrors.Classify(error) is var fault and not ServerFault.None)
            {
                throw ServerErrors.Explain(error, fault, _plan.Table, change);
            }

            ExceptionDispatchInfo.Throw(error);
            return broken;
        }
        catch (Exception error) when (error is RowChangeException || ServerErrors.Classify(error) is not ServerFault.None)
        {
            return error;
        }
    }

    /// <summary>Stores changes in their usual order.</summary>
    /// <param name="session">Savepoint that receives the statements.</param>
    /// <param name="updates">Updates with a changed value.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the work.</returns>
    private async Task RunTogetherAsync(RelationalSession session, List<PlannedChange> updates, CancellationToken cancellationToken)
    {
        foreach (var group in _plan.Deletes.Chunk(ServerStatements.GroupSize))
        {
            _current = group is [var single] ? single : null;
            var statement = _statements.Delete(Array.ConvertAll(group, static change => change.Key));
            Verify(await session.ExecuteAsync(statement.Configure, null, cancellationToken).ConfigureAwait(false), group.Length, group[0]);
        }

        foreach (var change in updates)
        {
            await RunAsync(session, change, cancellationToken).ConfigureAwait(false);
        }

        foreach (var change in _plan.Inserts)
        {
            await RunAsync(session, change, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Tries every waiting change once.</summary>
    /// <param name="waiting">Changes.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The changes that still wait, and the refusal of the first of them.</returns>
    /// <exception cref="RowChangeException">A change is wrong in any order.</exception>
    private async Task<(List<PlannedChange> Left, Exception? Error)> PassAsync(List<PlannedChange> waiting, CancellationToken cancellationToken)
    {
        var left = new List<PlannedChange>();
        Exception? first = null;
        foreach (var change in waiting)
        {
            var error = await TryAsync((session, token) => RunAsync(session, change, token), cancellationToken).ConfigureAwait(false);
            if (error is null)
            {
                continue;
            }

            if (error is RowChangeException refused)
            {
                throw refused;
            }

            var fault = ServerErrors.Classify(error);
            if (fault is not (ServerFault.Duplicate or ServerFault.Reference))
            {
                throw ServerErrors.Explain(error, fault, _plan.Table, change);
            }

            left.Add(change);
            first ??= error;
        }

        return (left, first);
    }

    /// <summary>Clears the unique values of one waiting row, so that another row can take them.</summary>
    /// <param name="waiting">Changes that wait for each other.</param>
    /// <param name="vacated">Changes whose values were cleared already.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Whether a value was cleared.</returns>
    private async Task<bool> VacateAsync(List<PlannedChange> waiting, HashSet<PlannedChange> vacated, CancellationToken cancellationToken)
    {
        foreach (var change in waiting)
        {
            var values = change.Kind is RowChangeKind.Update ? _statements.Vacate(change) : [];
            if (values.Length == 0 || !vacated.Add(change))
            {
                continue;
            }

            var statement = _statements.Update(change.Key, values);
            if (await TryAsync((session, token) => session.ExecuteAsync(statement.Configure, null, token), cancellationToken).ConfigureAwait(false) is null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Stores one change.</summary>
    /// <param name="session">Savepoint that receives the statements.</param>
    /// <param name="change">Change.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the statement.</returns>
    private async Task RunAsync(RelationalSession session, PlannedChange change, CancellationToken cancellationToken)
    {
        _current = change;
        if (_inserts.TryGetValue(change.Index, out var insert))
        {
            InsertedKeys[insert] = await InsertAsync(session, change, cancellationToken).ConfigureAwait(false);
            return;
        }

        var statement = change.Kind is RowChangeKind.Delete ? _statements.Delete(change.Key) : _statements.Update(change.Key, change.Values);
        Verify(await session.ExecuteAsync(statement.Configure, null, cancellationToken).ConfigureAwait(false), 1, change);
    }

    /// <summary>Adds one row.</summary>
    /// <param name="session">Savepoint that receives the statements.</param>
    /// <param name="change">New row.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The stored key, or null when the source did not return it.</returns>
    private async Task<object?[]?> InsertAsync(RelationalSession session, PlannedChange change, CancellationToken cancellationToken)
    {
        var statement = _statements.Insert(change);
        if (_statements.ReturnsKey)
        {
            object?[]? stored = null;
            await foreach (var key in session.QueryAsync(statement.Configure, null, Key, cancellationToken).ConfigureAwait(false))
            {
                stored = key;
            }

            Verify(stored is null ? 0 : 1, 1, change);
            return stored;
        }

        Verify(await session.ExecuteAsync(statement.Configure, null, cancellationToken).ConfigureAwait(false), 1, change);
        return await AssignedKeyAsync(session, change, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Completes the typed key of a new row with the number that the source assigned.</summary>
    /// <param name="session">Savepoint that receives the statements.</param>
    /// <param name="change">New row.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The key, or null when a default of another kind is part of it.</returns>
    private async Task<object?[]?> AssignedKeyAsync(RelationalSession session, PlannedChange change, CancellationToken cancellationToken)
    {
        var row = change.After(_plan.Table.Columns.Count);
        var key = Array.ConvertAll(_plan.Key, column => row[column]);
        for (var index = 0; index < key.Length; index++)
        {
            if (key[index] is not (null or DefaultValue))
            {
                continue;
            }

            if (!_plan.Table.Columns[_plan.Key[index]].IsIdentity || _countsTriggers)
            {
                return null;
            }

            await foreach (var number in session.QueryAsync(_statements.AssignedKey.Configure, null, static record => record.GetValue(0), cancellationToken).ConfigureAwait(false))
            {
                key[index] = number;
            }
        }

        return key;
    }

    /// <summary>Reads a returned key.</summary>
    /// <param name="record">Returned row.</param>
    /// <returns>Values in key order.</returns>
    private object?[] Key(IDataRecord record)
    {
        var key = new object?[_plan.Key.Length];
        for (var index = 0; index < key.Length; index++)
        {
            key[index] = _cell is null ? record.GetValue(index) : _cell(record, index);
        }

        return key;
    }
}
