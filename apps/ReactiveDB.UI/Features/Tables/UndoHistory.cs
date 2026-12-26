// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Concurrency;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Takes back changes that were saved in a ReactiveDB database, and asks about rows that were changed again.</summary>
internal static class UndoHistory
{
    /// <summary>Tells that there is nothing to take back.</summary>
    internal const string Nothing = "There is no saved change to undo.";

    /// <summary>Gets the saved changes of the database that a command acts on.</summary>
    /// <param name="target">Source or table.</param>
    /// <returns>The changes, or null when the source cannot undo them.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static UndoLog? LogOf(CommandTarget target) => NativeDatabases.StoreOf(target.Session, target.Item)?.Undo;

    /// <summary>Gets the latest change that is not itself an undo.</summary>
    /// <param name="target">Source or table.</param>
    /// <returns>The change, or null.</returns>
    internal static UndoEntry? Latest(CommandTarget target)
    {
        foreach (var entry in LogOf(target)?.Entries.Value ?? [])
        {
            if (!entry.IsUndo)
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>Takes the latest change back.</summary>
    /// <param name="target">Source or table.</param>
    /// <returns>Completion of the operation.</returns>
    internal static Task UndoLatestAsync(CommandTarget target)
    {
        if (Latest(target) is { } entry && LogOf(target) is { } log)
        {
            return UndoAsync(target.Shell, target.Source, log, entry);
        }

        target.Shell.Work.Report(Nothing);
        return Task.CompletedTask;
    }

    /// <summary>Lists the saved changes and offers to take each of them back.</summary>
    /// <param name="target">Source or table.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        if (LogOf(target) is not { } log)
        {
            return;
        }

        UndoEntry? chosen = null;
        var list = UndoList.Create(Choose, target.Shell.Dialogs.FocusClose);
        var body = new StackPanel { Spacing = UndoList.Gap };
        body.Children.AddRange([Build.Text("Changes that this application saved in the last 30 minutes, newest first. Undoing one can be undone again.", Palette.Muted), list.View]);
        using var following = log.Entries.ObserveOn(AvaloniaScheduler.For(Dispatcher.UIThread)).Subscribe(list.Show);
        list.Show(log.Entries.Value);
        _ = await target.Shell.Dialogs.ShowAsync("Undo history", body, null, null, new() { IsWide = true });
        if (chosen is not null)
        {
            await UndoAsync(target.Shell, target.Source, log, chosen);
        }

        void Choose(UndoEntry entry)
        {
            chosen = entry;
            target.Shell.Dialogs.Dismiss();
        }
    }

    /// <summary>Takes a change back.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="log">Saved changes.</param>
    /// <param name="entry">Change.</param>
    /// <returns>Completion of the operation.</returns>
    private static async Task UndoAsync(AppShell shell, IDataSession session, UndoLog log, UndoEntry entry)
    {
        if (entry.Refusal is { } refusal)
        {
            await shell.Dialogs.MessageAsync("This change cannot be undone", refusal);
            return;
        }

        var outcome = await RunAsync(UndoConflictPolicy.Report);
        if (outcome is { Conflicts: { Count: > 0 } conflicts })
        {
            outcome = await AskAsync(shell, conflicts) is { } policy ? await RunAsync(policy) : null;
        }

        if (outcome is null)
        {
            return;
        }

        shell.Work.Report($"{entry.Title}. {StatusText.Rows(outcome.Restored)} restored.");
        await OpenTables.RefreshAsync(shell, session);
        await shell.RefreshAsync(session);

        async Task<UndoOutcome?> RunAsync(UndoConflictPolicy policy) =>
            (await shell.Work.RunAsync(new(entry.Title, session) { Loss = WorkRequest.Repeat }, async (_, token) => await log.UndoAsync(entry, policy, token).ConfigureAwait(false))).Result;
    }

    /// <summary>Asks what happens to rows that were changed again.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="conflicts">Rows.</param>
    /// <returns>The choice, or null to undo nothing.</returns>
    private static async Task<UndoConflictPolicy?> AskAsync(AppShell shell, IReadOnlyList<UndoConflict> conflicts)
    {
        var items = new List<ConflictItem>(conflicts.Count);
        foreach (var conflict in conflicts)
        {
            items.Add(ConflictItem.Create(conflict.Table, conflict.Change, conflict.Current) with { Explanation = "This row was changed again after the change that you undo." });
        }

        var view = ConflictView.Create(items, new("Restore the earlier values of these rows too", "Leave these rows as they are and undo the rest", "Saved", "Earlier", "Now"), false);
        var title = conflicts.Count == 1 ? "A row was changed again" : $"{StatusText.Rows(conflicts.Count)} were changed again";
        if (!await shell.Dialogs.ShowAsync(title, view, "Undo", static (_, _) => Task.CompletedTask, new() { IsWide = true, Start = view.FocusChoice }))
        {
            return null;
        }

        return view.KeepsMine[0] ? UndoConflictPolicy.Overwrite : UndoConflictPolicy.Skip;
    }
}
