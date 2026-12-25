// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Tables;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Tables;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Stores the changes of a table in one transaction, and asks about rows that somebody else changed meanwhile.</summary>
/// <param name="shell">Application.</param>
/// <param name="rows">Rows with their unsaved changes.</param>
/// <param name="actions">Changes the rows.</param>
/// <param name="show">Goes to a column of a changed row, and tells whether the place of the row is known.</param>
/// <param name="reload">Reads the rows again.</param>
internal sealed class RowSaver(AppShell shell, TableRows rows, RowActions actions, Func<RowEdit, int, bool> show, Action reload)
{
    /// <summary>Most characters of a script that are shown. The editor receives all of it.</summary>
    private const int PreviewLength = 50_000;

    /// <summary>Height of a script.</summary>
    private const double PreviewHeight = 320;

    /// <summary>Unsaved changes.</summary>
    private readonly EditBuffer _edits = rows.Edits!;

    /// <summary>Gets a value indicating whether the changes are being stored.</summary>
    internal bool IsSaving => rows.IsSaving;

    /// <summary>Gets the number of changed rows as text.</summary>
    internal string Changes => StatusText.Count(_edits.Summary.Value.Total, "change");

    /// <summary>Gets what to do about a row that cannot be shown.</summary>
    private string Elsewhere => rows.IsComplete
        ? "Its row was deleted. Undo the change, or discard the changes."
        : "Its row has another place now. Find the row to correct it, or discard the changes.";

    /// <summary>Stores the changes.</summary>
    /// <returns>Whether everything is stored now.</returns>
    internal async Task<bool> SaveAsync()
    {
        if (IsSaving || !rows.HasChanges)
        {
            return !IsSaving;
        }

        if (ShowProblem())
        {
            return false;
        }

        var (isSaved, isMissing) = (false, false);
        rows.IsSaving = true;
        try
        {
            (var saves, isMissing) = await shell.MissingFiles.AskAsync(rows.Session);
            isSaved = saves && await SaveAllAsync(isMissing);
        }
        finally
        {
            rows.IsSaving = false;
        }

        if (isSaved && isMissing)
        {
            await shell.MissingFiles.CopyAsync(rows.Session);
        }

        return isSaved;
    }

    /// <summary>Goes to the first value that cannot be saved.</summary>
    /// <returns>Whether there is one.</returns>
    internal bool ShowProblem()
    {
        if (_edits.ExplainProblem() is not { } problem)
        {
            return false;
        }

        // The explanation of the current cell appears above the buttons.
        if (!show(problem.Edit, problem.Column))
        {
            shell.Work.Fail($"{problem.Edit.Refusal?.Message} {Elsewhere}");
        }

        return true;
    }

    /// <summary>Discards every change after a question, also the one that still reads its rows.</summary>
    /// <returns>Completion of the change.</returns>
    internal async Task DiscardAsync()
    {
        if (!await shell.Dialogs.ConfirmAsync("Discard changes?", $"{Changes} of {rows.Table.Item.Name} will be lost.", "Discard", true))
        {
            return;
        }

        if (IsSaving)
        {
            // A save that waited for a change began while the question was open.
            _ = actions.Refuses();
            return;
        }

        actions.Stop();
        _edits.Clear();
    }

    /// <summary>Shows the statements that store the changes.</summary>
    /// <returns>Completion of the dialog.</returns>
    internal async Task PreviewAsync()
    {
        if (ShowProblem())
        {
            return;
        }

        var sql = await Task.Run(rows.Preview);
        var text = new TextBox
        {
            Text = sql.Length > PreviewLength ? $"{sql.AsSpan(0, PreviewLength)}\n…" : sql,
            IsReadOnly = true,
            AcceptsReturn = true,
            FontFamily = Build.Monospace,
            TextWrapping = TextWrapping.NoWrap,
            MaxHeight = PreviewHeight,
        };
        AutomationProperties.SetName(text, "Statements");
        var open = Build.Action("Open in an editor", "Open the complete script in an editor. Nothing is saved.", () =>
        {
            shell.Dialogs.Dismiss();
            shell.OpenEditor?.Invoke(rows.Session, sql, $"Changes of {rows.Table.Item.Name}");
        });
        await shell.Dialogs.ShowAsync($"Statements for {Changes}", text, null, null, new() { IsWide = true, Extra = [open] });
    }

    /// <summary>Asks what happens to the changes before the page closes.</summary>
    /// <param name="save">Stores the changes, and locks the inputs meanwhile. The result tells whether everything is stored.</param>
    /// <returns>Whether the page can close.</returns>
    internal async ValueTask<bool> CanCloseAsync(Func<Task<bool>> save)
    {
        if (rows.IsChanging)
        {
            if (!await shell.Dialogs.ConfirmAsync("Close without the latest change?", $"The rows of {rows.Table.Item.Name} that it changes are still being read.", "Close", true))
            {
                return false;
            }

            // A save that waited for the change goes on with the other ones.
            var changing = rows.Changing;
            actions.Stop();
            await changing;
        }

        if (IsSaving)
        {
            shell.Work.Report("The changes are being saved. Close this page when that is done.");
            return false;
        }

        if (!rows.HasChanges)
        {
            return true;
        }

        var discards = false;
        var discard = Build.Action("Discard", "Close without saving", () =>
        {
            discards = true;
            shell.Dialogs.Dismiss();
        });
        var text = Build.Text($"{Changes} of {rows.Table.Item.Name} are not saved.");
        if (_edits.Summary.Value.Total == 1)
        {
            text.Text = $"{Changes} of {rows.Table.Item.Name} is not saved.";
        }

        var saves = await shell.Dialogs.ShowAsync("Save the changes?", text, "Save", static (_, _) => Task.CompletedTask, new() { Extra = [discard] });
        return discards || (saves && await save());
    }

    /// <summary>Names the choices for a row that one side deleted, where no values compete.</summary>
    /// <param name="item">Row.</param>
    /// <param name="kind">Change that is not stored.</param>
    /// <param name="exists">Whether the row is still stored.</param>
    /// <returns>The row with suitable names.</returns>
    private static ConflictItem NameChoices(ConflictItem item, RowChangeKind kind, bool exists) => (kind, exists) switch
    {
        (RowChangeKind.Delete, true) => item with { KeepMine = "Delete the row anyway", KeepCurrent = "Keep the row" },
        (_, false) => item with { KeepMine = "Add the row again with my values", KeepCurrent = "Leave the row deleted and drop my change" },
        _ => item,
    };

    /// <summary>Stores the changes and asks about rows that somebody else changed, until everything is stored.</summary>
    /// <param name="isMissing">Whether the file of the database no longer exists.</param>
    /// <returns>Whether everything is stored now.</returns>
    private async Task<bool> SaveAllAsync(bool isMissing)
    {
        while (await StoreAsync() is { } outcome)
        {
            if (outcome.Conflicts.Count == 0)
            {
                await FinishAsync(outcome.Applied, isMissing);
                return true;
            }

            if (!await ResolveAsync(outcome.Conflicts))
            {
                return false;
            }

            if (rows.HasChanges)
            {
                continue;
            }

            // Only the current values were kept, so there is nothing left to store.
            reload();
            return true;
        }

        return false;
    }

    /// <summary>Stores the changes once.</summary>
    /// <returns>The outcome, or null after a failure that was reported.</returns>
    private async Task<ApplyOutcome?> StoreAsync()
    {
        RowChangeException? refused = null;
        var (succeeded, outcome) = await shell.Work.RunAsync(new($"Save {Changes} of {rows.Table.Item.Name}", rows.Session), async (_, token) =>
        {
            try
            {
                return await rows.SaveAsync(token).ConfigureAwait(false);
            }
            catch (RowChangeException error)
            {
                // The row that is to blame gets a mark, and the message is reported beside it.
                refused = error;
                return null;
            }
        });
        if (refused is null)
        {
            return succeeded ? outcome : null;
        }

        if (_edits.Reject(refused) is { } edit && !show(edit, refused.Column is { } name ? rows.IndexOf(name) : -1))
        {
            shell.Work.Fail($"{refused.Message} {Elsewhere}");
            return null;
        }

        shell.Work.Report(refused);
        return null;
    }

    /// <summary>Reads the stored rows and then forgets the changes, so that the earlier values do not appear in between.</summary>
    /// <param name="applied">Number of stored rows.</param>
    /// <param name="isMissing">Whether the file of the database no longer exists.</param>
    /// <returns>Completion of the change.</returns>
    private async Task FinishAsync(long applied, bool isMissing)
    {
        var summary = _edits.Summary.Value;
        reload();
        await rows.SettleAsync();
        _edits.Clear();
        rows.Saves++;
        var changes = $"{StatusText.Count(applied, "change")} of {rows.Table.Item.Name}";
        shell.Work.Report(isMissing
            ? $"Kept {changes} in the open database only, because its file no longer exists. Save a copy to keep the changes."
            : $"Saved {changes}.");
        if (rows.Table.Item.Rows is not null && summary.Added != summary.Deleted)
        {
            // The list of tables shows how many rows there are. The rows can be changed again without waiting for it.
            shell.RefreshAsync(rows.Session).Watch();
        }
    }

    /// <summary>Asks which values to keep.</summary>
    /// <param name="conflicts">Rows that are different in the source.</param>
    /// <returns>Whether the user decided.</returns>
    private async Task<bool> ResolveAsync(IReadOnlyList<RowConflict> conflicts)
    {
        var changes = _edits.Changes();
        var items = new List<ConflictItem>(conflicts.Count);
        foreach (var conflict in conflicts)
        {
            var change = changes[conflict.Index];
            items.Add(NameChoices(ConflictItem.Create(rows.Table, change, conflict.Current), change.Kind, conflict.Current is not null));
        }

        var view = ConflictView.Create(items, new("Save my values over the current ones", "Keep the current values and drop my change", "Original", "Yours", "Current"), true);
        var title = conflicts.Count == 1 ? "This row was changed meanwhile" : $"{StatusText.Rows(conflicts.Count)} were changed meanwhile";
        if (!await shell.Dialogs.ShowAsync(title, view, "Continue saving", static (_, _) => Task.CompletedTask, new() { IsWide = true, Start = view.FocusChoice }))
        {
            shell.Work.Report("Nothing was saved.");
            return false;
        }

        for (var index = 0; index < conflicts.Count; index++)
        {
            _edits.Resolve(conflicts[index], view.KeepsMine[index]);
        }

        return true;
    }
}
