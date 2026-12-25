// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Runtime.ExceptionServices;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Stores edits of SQLite, PostgreSQL, MySQL and SQL Server tables in one transaction.</summary>
/// <param name="database">Source.</param>
/// <param name="provider">Relational adapter.</param>
/// <param name="dialect">Writes names and literals.</param>
/// <param name="cell">Reads one value like the reader of the rows, or null to use the driver.</param>
internal sealed class ServerRowEditor(RelationalDatabase database, ProviderDialect provider, ISqlDialect dialect, Func<IDataRecord, int, object?>? cell = null) : IRowEditor
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public TableModel Prepare(TableModel table) => RowIdentity.Prepare(table, provider);

    /// <inheritdoc/>
    public async ValueTask<ApplyOutcome> ApplyAsync(TableModel table, IReadOnlyList<RowChange> changes, CancellationToken cancellationToken)
    {
        var plan = ChangePlan.Create(Prepare(table), changes);
        if (plan.Count == 0)
        {
            return new(0, []);
        }

        try
        {
            // The SQLite driver works on the calling thread.
            return await Task.Run(() => StoreAsync(plan, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (ConflictException conflict)
        {
            return new(0, conflict.Conflicts);
        }
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Preview(TableModel table, IReadOnlyList<RowChange> changes) => ChangeScript.Write(ChangePlan.Create(Prepare(table), changes), dialect, provider);

    /// <summary>Checks and stores changes in one transaction.</summary>
    /// <param name="plan">Changes.</param>
    /// <param name="cancellationToken">Stops the work and undoes it.</param>
    /// <returns>The outcome.</returns>
    private async Task<ApplyOutcome> StoreAsync(ChangePlan plan, CancellationToken cancellationToken)
    {
        var outcome = new ApplyOutcome(0, []);
        try
        {
            await RunAsync(ApplyOnceAsync, cancellationToken).ConfigureAwait(false);
            return outcome;
        }
        catch (Exception error) when (ServerErrors.Classify(error) is var fault and not ServerFault.None)
        {
            // Sources check some rules only when the transaction ends, and then they do not name the row.
            throw ServerErrors.Explain(error, fault, plan.Table, null);
        }

        async Task ApplyOnceAsync(RelationalSession session, CancellationToken token)
        {
            var statements = new ServerStatements(provider, dialect, plan);
            var conflicts = await FindConflictsAsync(session, statements, plan, token).ConfigureAwait(false);
            if (conflicts.Count != 0)
            {
                throw new ConflictException(conflicts);
            }

            var writer = new ServerTableWriter(session, provider, statements, plan, cell);
            outcome = new(await writer.ApplyAsync(token).ConfigureAwait(false), []) { InsertedKeys = writer.InsertedKeys };
        }
    }

    /// <summary>Runs a transaction and reports what ended it.</summary>
    /// <param name="work">Statements.</param>
    /// <param name="cancellationToken">Stops the work and undoes it.</param>
    /// <returns>Completion of the commit.</returns>
    private async Task RunAsync(Func<RelationalSession, CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        try
        {
            await database.TransactionAsync(work, cancellationToken).ConfigureAwait(false);
        }
        catch (AggregateException error) when (error.InnerExceptions is [var cause, ..])
        {
            // The connection was lost, so the client could not undo the work either. The server does that by itself.
            ExceptionDispatchInfo.Throw(cause);
        }
    }

    /// <summary>Locks the rows and compares them with their values when they were read.</summary>
    /// <param name="session">Transaction.</param>
    /// <param name="statements">Writes statements.</param>
    /// <param name="plan">Changes.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Every change whose row is different or gone.</returns>
    private async Task<IReadOnlyList<RowConflict>> FindConflictsAsync(RelationalSession session, ServerStatements statements, ChangePlan plan, CancellationToken cancellationToken)
    {
        var changes = plan.Existing();
        var current = new Dictionary<RowKey, object?[]>(changes.Count);
        foreach (var group in changes.Chunk(ServerStatements.GroupSize))
        {
            var projector = new RowProjector(plan.Table.Columns, cell);
            var statement = statements.Lock(Array.ConvertAll(group, static change => change.Key));
            await foreach (var row in session.QueryAsync(statement.Configure, null, projector.FromRecord, cancellationToken).ConfigureAwait(false))
            {
                current[RowKey.Of(row, plan.Key)] = row;
            }
        }

        return Conflicts.Find(plan, current);
    }
}
