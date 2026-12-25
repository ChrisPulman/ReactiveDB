// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Removes differences by changing one of the compared tables, or writes a script that does.</summary>
internal static class EqualizeDialog
{
    /// <summary>Most rows that one transaction changes, because the changes are kept in memory.</summary>
    private const int MaximumChanges = 100_000;

    /// <summary>Field with the side that changes.</summary>
    private const string Side = "side";

    /// <summary>Field with the chosen differences.</summary>
    private const string Scope = "scope";

    /// <summary>Field that chooses between a change and a script.</summary>
    private const string Script = "script";

    /// <summary>Asks which side changes, and changes it.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="store">All differences.</param>
    /// <param name="rows">Shown differences.</param>
    /// <param name="selection">Selected rows of the list.</param>
    /// <returns>Whether a table was changed.</returns>
    internal static async Task<bool> RunAsync(AppShell shell, DifferenceStore store, DifferenceRows rows, GridRange selection)
    {
        var sides = SidesOf(store.Plan);
        if (sides.Length == 0)
        {
            var (left, right) = (store.Plan.Left, store.Plan.Right);
            await shell.Dialogs.MessageAsync("Neither side can be changed", $"{left.Input.Label}: {left.Refusal}\n{right.Input.Label}: {right.Refusal}");
            return false;
        }

        var selected = Math.Min(selection.Bottom, rows.Count - 1) - selection.Top + 1;
        FormField[] fields =
        [
            FormField.Choice(Side, "Table to change", sides) with { Help = "It receives the rows and values of the other side." },
            FormField.Choice(Scope, "Differences", new($"All {rows.Count:N0} in the list", false), new($"Only the {StatusText.Rows(selected)} selected", true)),
            FormField.Choice(Script, "How", new("Change the table now, in one transaction", false), new("Write a script and change nothing", true)),
        ];
        if (await FormDialog.ShowAsync(shell, new("Make the tables equal", "Continue", fields)) is not { } values)
        {
            return false;
        }

        var range = values.Flag(Scope) ? (From: selection.Top, To: selection.Top + selected) : (From: 0, To: rows.Count);
        if (range.To - range.From > MaximumChanges)
        {
            const string advice = "Select fewer rows, or replace the rows of the whole table with \"Copy to…\".";
            await shell.Dialogs.MessageAsync("Too many differences", $"{range.To - range.From:N0} rows differ, and at most {MaximumChanges:N0} can be changed in one transaction. {advice}");
            return false;
        }

        var changesRight = values.Flag(Side);
        var inputs = shell.Inputs;
        var (succeeded, changes) = await shell.Work.RunAsync(
            new($"Reading {StatusText.Count(range.To - range.From, "difference")}"),
            (_, token) => Task.Run(() => ReadAsync(store, rows, range, changesRight, token), token));
        return succeeded && await FinishAsync(shell, store.Plan.SideOf(changesRight), changes!, values.Flag(Script), inputs);
    }

    /// <summary>Lists the sides that can be changed.</summary>
    /// <param name="plan">What is compared.</param>
    /// <returns>Choices, the right side first.</returns>
    private static FormChoice[] SidesOf(ComparePlan plan)
    {
        var sides = new List<FormChoice>();
        if (plan.Right.Refusal is null)
        {
            sides.Add(new($"Right: {plan.Right.Input.Label}", true));
        }

        if (plan.Left.Refusal is null)
        {
            sides.Add(new($"Left: {plan.Left.Input.Label}", false));
        }

        return [.. sides];
    }

    /// <summary>Shows the changes as a script or stores them.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="side">Changed side.</param>
    /// <param name="changes">Changes.</param>
    /// <param name="isScript">Whether nothing is changed.</param>
    /// <param name="inputs">Number of keys and clicks before the differences were read.</param>
    /// <returns>Whether the table was changed.</returns>
    private static async Task<bool> FinishAsync(AppShell shell, CompareTable side, List<RowChange> changes, bool isScript, long inputs)
    {
        if (!isScript)
        {
            return await ApplyAsync(shell, side, changes, shell.Interrupts(inputs));
        }

        var session = side.Input.Session;
        var sql = await Task.Run(() => session.Editor!.Preview(side.Side.Table, changes));
        shell.OpenEditor?.Invoke(session, sql, $"{side.Side.Table.Item.Name} changes");
        return false;
    }

    /// <summary>Converts differences to changes.</summary>
    /// <param name="store">All differences.</param>
    /// <param name="rows">Shown differences.</param>
    /// <param name="range">First position and the position after the last one.</param>
    /// <param name="changesRight">Whether the second side changes.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Changes.</returns>
    private static async Task<List<RowChange>> ReadAsync(DifferenceStore store, DifferenceRows rows, (int From, int To) range, bool changesRight, CancellationToken cancellationToken)
    {
        var converter = new DifferenceChanges(store.Comparer, store.Plan.SideOf(changesRight).Side.Table, changesRight);
        return (await rows.ReadAsync(range.From, range.To, cancellationToken).ConfigureAwait(false)).ConvertAll(converter.Convert);
    }

    /// <summary>Changes a table after a confirmation.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="side">Changed side.</param>
    /// <param name="changes">Changes.</param>
    /// <param name="isLate">Whether the user has continued with something else while the differences were read.</param>
    /// <returns>Whether the table was changed.</returns>
    private static async Task<bool> ApplyAsync(AppShell shell, CompareTable side, List<RowChange> changes, bool isLate)
    {
        var deleted = changes.FindAll(static change => change.Kind is RowChangeKind.Delete).Count;
        var added = changes.FindAll(static change => change.Kind is RowChangeKind.Insert).Count;
        var parts = new List<string>();
        foreach (var (count, action) in ((int Count, string Action)[])[(added, "adds"), (changes.Count - added - deleted, "changes"), (deleted, "deletes")])
        {
            if (count != 0)
            {
                parts.Add($"{action} {StatusText.Rows(count)}");
            }
        }

        var end = side.Input.Session is NativeSession ? string.Empty : " It cannot be undone here.";
        if (!await shell.Dialogs.ConfirmAsync($"Change {side.Input.Label}?", $"This {string.Join(", ", parts)}. Either all of it is stored or nothing.{end}", "Change", deleted != 0, isLate: isLate))
        {
            return false;
        }

        var inputs = shell.Inputs;
        var session = side.Input.Session;
        var (succeeded, outcome) = await shell.Work.RunAsync(
            new($"Changing {side.Input.Label}", session) { Loss = "Nothing is changed." },
            (_, token) => Task.Run(() => session.Editor!.ApplyAsync(side.Side.Table, changes, token).AsTask(), token));
        if (!succeeded || outcome is null)
        {
            return false;
        }

        if (outcome.Conflicts.Count != 0)
        {
            var text = $"{StatusText.Rows(outcome.Conflicts.Count)} changed after the comparison. Compare again and repeat the change.";
            await shell.Dialogs.MessageAsync("Nothing was changed", text, shell.Interrupts(inputs));
            return false;
        }

        await OpenTables.RefreshAsync(shell, session);
        await shell.RefreshAsync(session);
        shell.Work.Report($"Stored {StatusText.Count(outcome.Applied, "change")} in {side.Input.Label}");
        return true;
    }
}
