// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Counts, confirms and makes the change of a task in one transaction.</summary>
/// <param name="shell">Application.</param>
/// <param name="source">Source.</param>
internal sealed class ChangeRunner(AppShell shell, GuideSource source)
{
    /// <summary>Gets the latest change while it can be undone, or null.</summary>
    internal UndoEntry? Undoable { get; private set; }

    /// <summary>Describes the button of a change.</summary>
    /// <param name="change">Change.</param>
    /// <param name="count">Number of rows, or null while it is not known.</param>
    /// <returns>The text without an ellipsis.</returns>
    internal static string Describe(GuideChange change, long? count)
    {
        if (change.IsDesign)
        {
            return change.Verb;
        }

        return count is { } rows ? $"{change.Verb} {StatusText.Rows(rows)}" : $"{change.Verb} rows";
    }

    /// <summary>Runs a script that changes the structure.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Script. ReactiveDB runs all of it or nothing.</param>
    /// <param name="cancellationToken">Stops the script.</param>
    /// <returns>The number of changed rows.</returns>
    internal static async Task<long> ScriptAsync(IDataSession session, string sql, CancellationToken cancellationToken) => session is NativeSession native
        ? await native.BatchAsync(sql, cancellationToken).ConfigureAwait(false)
        : (await session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false)).Affected;

    /// <summary>Counts the rows that change.</summary>
    /// <param name="session">Source.</param>
    /// <param name="change">Change of rows.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>The number of rows.</returns>
    internal static async Task<long> CountAsync(IDataSession session, GuideChange change, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(change.Count, cancellationToken).ConfigureAwait(false);
        var count = 0L;
        await foreach (var row in result.Rows!.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            count += Convert.ToInt64(row[0], CultureInfo.InvariantCulture);
        }

        return count;
    }

    /// <summary>Makes a change without asking.</summary>
    /// <param name="session">Source.</param>
    /// <param name="change">Change.</param>
    /// <param name="description">Text of the entry in the undo log.</param>
    /// <param name="cancellationToken">Undoes the change.</param>
    /// <returns>The committed version of a ReactiveDB database, or null for other sources and for a changed definition.</returns>
    /// <exception cref="NotSupportedException">The source is a file that is only read.</exception>
    internal static async Task<long?> ApplyAsync(IDataSession session, GuideChange change, string description, CancellationToken cancellationToken)
    {
        if (change is not { Before.Length: > 0, Receiver: { } receiver })
        {
            return await WriteAsync(session, change, description, cancellationToken).ConfigureAwait(false);
        }

        _ = await ScriptAsync(session, change.Before, cancellationToken).ConfigureAwait(false);
        try
        {
            return await WriteAsync(session, change, description, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // Every row is as before. The new table is empty and would stop the next attempt.
            await RemoveAsync(session, receiver.Item, error).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Asks the user and makes the change.</summary>
    /// <param name="change">Change.</param>
    /// <returns>Whether the change was made.</returns>
    internal async Task<bool> RunAsync(GuideChange change)
    {
        var count = 0L;
        if (!change.IsDesign)
        {
            (var isCounted, count) = await shell.Work.RunAsync($"Counting rows of {change.Table.Item.Name}", token => Task.Run(() => CountAsync(source.Session, change, token), token));
            if (!isCounted)
            {
                return false;
            }

            if (count == 0)
            {
                shell.Work.Report("No row needs this change");
                return false;
            }
        }

        var action = Describe(change, count);
        if (!await AskAsync(change, action))
        {
            return false;
        }

        var request = new WorkRequest($"Changing {change.Table.Item.Name}", source.Session) { Loss = WorkRequest.Repeat };
        var (succeeded, version) = await shell.Work.RunAsync(request, (_, token) => Task.Run(() => ApplyAsync(source.Session, change, action, token), token));
        if (!succeeded)
        {
            return false;
        }

        Undoable = Find(version);
        shell.Work.Report(change.IsDesign ? change.Outcome : $"{StatusText.Rows(count)} {change.Outcome}");
        await shell.RefreshAsync(source.Session);
        return true;
    }

    /// <summary>Returns the rows of the latest change to their earlier values.</summary>
    /// <returns>Whether the rows are restored. A failure is reported.</returns>
    internal async Task<bool> UndoAsync()
    {
        if (Undoable is not { } entry || source.Session is not NativeSession native)
        {
            return false;
        }

        var (succeeded, outcome) = await shell.Work.RunAsync(new(entry.Title, native), (_, token) => native.Undo.UndoAsync(entry, token).AsTask());
        if (!succeeded || outcome is null)
        {
            return false;
        }

        if (outcome.Conflicts.Count != 0)
        {
            shell.Work.Report($"{StatusText.Rows(outcome.Conflicts.Count)} changed again since then, so nothing was undone");
            return false;
        }

        Undoable = null;
        shell.Work.Report($"{StatusText.Rows(outcome.Restored)} restored");
        await shell.RefreshAsync(native);
        return true;
    }

    /// <summary>Removes a new table after the change that needed it has failed.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">New table.</param>
    /// <param name="error">Reason of the failure.</param>
    /// <returns>Completion of the removal.</returns>
    /// <exception cref="InvalidOperationException">The table could not be removed. The message has both reasons.</exception>
    private static async Task RemoveAsync(IDataSession session, CatalogItem table, Exception error)
    {
        try
        {
            _ = await ScriptAsync(session, session.Dialect.Script([session.Dialect.Drop(table)]), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception second)
        {
            throw new InvalidOperationException($"{ErrorText.For(error)} The new empty table {table.Name} could not be removed: {ErrorText.For(second)}", error);
        }
    }

    /// <summary>Runs the statements of a change in one transaction.</summary>
    /// <param name="session">Source.</param>
    /// <param name="change">Change.</param>
    /// <param name="description">Text of the entry in the undo log.</param>
    /// <param name="cancellationToken">Undoes the change.</param>
    /// <returns>The committed version of a ReactiveDB database, or null for other sources and for a changed definition.</returns>
    /// <exception cref="NotSupportedException">The source is a file that is only read.</exception>
    private static async Task<long?> WriteAsync(IDataSession session, GuideChange change, string description, CancellationToken cancellationToken)
    {
        switch (session)
        {
            case NativeSession when change.IsDesign:
            {
                _ = await ScriptAsync(session, change.Sql, cancellationToken).ConfigureAwait(false);
                return null;
            }

            case NativeSession native:
            {
                return await native.Undo.WriteAsync(
                    $"{description} of {change.Table.Item.Name}",
                    change.Receiver is { } receiver ? [change.Table, receiver] : [change.Table],
                    async (transaction, token) =>
                    {
                        foreach (var statement in change.Statements)
                        {
                            _ = await transaction.ExecuteSqlAsync(statement, token).ConfigureAwait(false);
                        }
                    },
                    cancellationToken).ConfigureAwait(false);
            }

            case ProviderSession provider:
            {
                await provider.TransactionAsync(
                    async (transaction, token) =>
                    {
                        foreach (var statement in change.Statements)
                        {
                            _ = await transaction.ExecuteAsync(statement, null, token).ConfigureAwait(false);
                        }
                    },
                    cancellationToken).ConfigureAwait(false);
                return null;
            }

            default:
            {
                throw new NotSupportedException($"{session.Name} cannot be changed.");
            }
        }
    }

    /// <summary>Finds a change that ReactiveDB remembers. Another page can have changed rows since then.</summary>
    /// <param name="version">Version that the change committed, or null.</param>
    /// <returns>The entry, or null when the change cannot be undone.</returns>
    private UndoEntry? Find(long? version)
    {
        if (version is null || source.Session is not NativeSession native)
        {
            return null;
        }

        foreach (var entry in native.Undo.Entries.Value)
        {
            if (entry.Refusal is null && entry.After?.Version == version)
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>Asks whether to make a change.</summary>
    /// <param name="change">Change.</param>
    /// <param name="action">What the button does.</param>
    /// <returns>Whether the user agrees.</returns>
    private Task<bool> AskAsync(GuideChange change, string action)
    {
        var title = change.IsDesign ? $"{action}?" : $"{action} of {GuideTables.Name(change.Table.Item)}?";
        var text = change.Text.Length == 0 ? Consequence(change) : $"{change.Text}\n\n{Consequence(change)}";
        return shell.Dialogs.ConfirmAsync(title, text, action, change.IsDanger);
    }

    /// <summary>Explains whether the change can be undone.</summary>
    /// <param name="change">Change.</param>
    /// <returns>One sentence.</returns>
    private string Consequence(GuideChange change)
    {
        if (change.IsDesign)
        {
            return "Every statement runs together. If one of them fails, nothing changes.";
        }

        if (source.Flavor is not SqlFlavor.Native)
        {
            return "All rows change together or not at all. The change cannot be undone here, so make a backup first when you are not sure.";
        }

        return change.Table.RowKey.Count == 0
            ? $"All rows change together or not at all. The change cannot be undone, because {change.Table.Item.Name} has no primary key."
            : "All rows change together or not at all. You can undo the change on this page afterwards.";
    }
}
