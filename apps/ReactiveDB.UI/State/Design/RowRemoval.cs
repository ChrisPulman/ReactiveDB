// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Deletes every row of a table.</summary>
internal static class RowRemoval
{
    /// <summary>Writes the step. Servers refuse the quick way while other tables refer to the table.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <returns>The step.</returns>
    internal static DesignStep Write(ISqlDialect dialect, TableModel table)
    {
        var isQuick = dialect == SqlDialects.Native || (dialect != SqlDialects.Sqlite && table.ReferencedBy.Count == 0);
        return new($"{(isQuick ? "TRUNCATE TABLE" : "DELETE FROM")} {dialect.Relation(table.Item)}", $"Delete all rows of {table.Item.Name}", LosesData: true);
    }

    /// <summary>Reports whether the rows can be restored afterwards.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <returns>Whether the source keeps the earlier rows for a while.</returns>
    internal static bool CanUndo(IDataSession session, TableModel table) => session is NativeSession && table.RowKey.Count != 0 && table.Item.Database is null;

    /// <summary>Runs the step, and remembers the earlier rows where that is possible.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="steps">Step.</param>
    /// <param name="progress">Receives the progress.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Completion of the work.</returns>
    internal static Task RunAsync(IDataSession session, TableModel table, IReadOnlyList<DesignStep> steps, IProgress<WorkProgress> progress, CancellationToken cancellationToken) =>
        session is NativeSession native && CanUndo(session, table)
            ? native.Undo.TrackAsync(steps[0].Summary, [table], token => new(DesignRun.RunAsync(session, steps, progress, token)), cancellationToken).AsTask()
            : DesignRun.RunAsync(session, steps, progress, cancellationToken);
}
