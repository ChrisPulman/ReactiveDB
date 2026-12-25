// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Stores edits of ReactiveDB tables in one transaction.</summary>
internal sealed class NativeRowEditor : IRowEditor
{
    /// <summary>Runs the transaction of a plan.</summary>
    private readonly Func<ChangePlan, Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> _write;

    /// <summary>Writes names and literals.</summary>
    private readonly ISqlDialect _dialect;

    /// <summary>Initializes a new instance of the <see cref="NativeRowEditor"/> class.</summary>
    /// <param name="write">Runs one transaction while no other writer of the session runs, and runs it again when a writer outside the session commits first.</param>
    /// <param name="dialect">Writes names and literals.</param>
    internal NativeRowEditor(Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> write, ISqlDialect dialect)
    {
        _write = (_, action, cancellationToken) => write(action, cancellationToken);
        _dialect = dialect;
    }

    /// <summary>Initializes a new instance of the <see cref="NativeRowEditor"/> class whose saved edits can be undone.</summary>
    /// <param name="undo">Runs the transactions and remembers the state before them.</param>
    /// <param name="dialect">Writes names and literals.</param>
    internal NativeRowEditor(UndoLog undo, ISqlDialect dialect)
    {
        _write = (plan, action, cancellationToken) => undo.WriteAsync(Describe(plan), [plan.Table], action, cancellationToken);
        _dialect = dialect;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public TableModel Prepare(TableModel table) => RowIdentity.Prepare(table, null);

    /// <inheritdoc/>
    public async ValueTask<ApplyOutcome> ApplyAsync(TableModel table, IReadOnlyList<RowChange> changes, CancellationToken cancellationToken)
    {
        var plan = ChangePlan.Create(Prepare(table), changes);
        if (plan.Count == 0)
        {
            return new(0, []);
        }

        var outcome = new ApplyOutcome(0, []);
        try
        {
            _ = await Task.Run(() => _write(plan, ApplyOnceAsync, cancellationToken).AsTask(), cancellationToken).ConfigureAwait(false);
            return outcome;
        }
        catch (ConflictException conflict)
        {
            return new(0, conflict.Conflicts);
        }

        async ValueTask ApplyOnceAsync(DatabaseTransaction transaction, CancellationToken token)
        {
            var conflicts = await Conflicts.FindAsync(transaction, _dialect, plan, token).ConfigureAwait(false);
            if (conflicts.Count != 0)
            {
                throw new ConflictException(conflicts);
            }

            var writer = new NativeEditWriter(transaction, _dialect, plan);
            outcome = new(await writer.ApplyAsync(token).ConfigureAwait(false), []) { InsertedKeys = writer.InsertedKeys };
        }
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Preview(TableModel table, IReadOnlyList<RowChange> changes) => ChangeScript.Write(ChangePlan.Create(Prepare(table), changes), _dialect, null);

    /// <summary>Describes changes for the list of changes that can be undone.</summary>
    /// <param name="plan">Changes.</param>
    /// <returns>A short text in the form of a command.</returns>
    private static string Describe(ChangePlan plan)
    {
        var rows = StatusText.Rows(plan.Count);
        var name = plan.Table.Item.Name;
        if (plan.Inserts.Count == plan.Count)
        {
            return $"Add {rows} to {name}";
        }

        return plan.Deletes.Count == plan.Count ? $"Delete {rows} from {name}" : $"Change {rows} of {name}";
    }
}
