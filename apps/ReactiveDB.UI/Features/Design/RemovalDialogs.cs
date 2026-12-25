// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Deletes entries and rows after a person has seen what is lost.</summary>
internal static class RemovalDialogs
{
    /// <summary>Command that takes a saved change back.</summary>
    private const string UndoCommand = "undo-change";

    /// <summary>Deletes an entry.</summary>
    /// <param name="target">Selected entry.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task DropAsync(CommandTarget target)
    {
        var (shell, session, item) = (target.Shell, target.Source, target.Item!);
        var (_, plan) = await shell.Work.RunAsync($"Checking {item.Name}", token => DropPlan.CreateAsync(session, item, token));
        var owner = item.Owner is { } name ? new CatalogItem(CatalogKind.Table, name, item.Schema, null, item.Database) : null;
        if (plan is null)
        {
            return;
        }

        if (!await DesignReview.ShowAsync(shell, Describe(session, item, plan) with { Question = () => DesignChange.CanChangeAsync(shell, session, owner ?? item) }))
        {
            return;
        }

        if (owner is not null)
        {
            await DesignChange.FollowAsync(shell, session, item, null);
        }

        await DesignChange.ShowAsync(shell, session, owner ?? item, owner);
        shell.Work.Report($"Deleted {item.Name}.");
    }

    /// <summary>Deletes every row of a table.</summary>
    /// <param name="target">Selected table.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task DeleteRowsAsync(CommandTarget target)
    {
        var (shell, session, item) = (target.Shell, target.Source, target.Relation!);
        var (succeeded, (table, users)) = await shell.Work.RunAsync($"Counting the rows of {item.Name}", async token =>
        (
            await RowTotal.ReadAsync(session, await session.DescribeAsync(item, token).ConfigureAwait(false), token).ConfigureAwait(false),
            await Dependents.FindAsync(session, item, token).ConfigureAwait(false)));
        if (!succeeded)
        {
            return;
        }

        var canUndo = RowRemoval.CanUndo(session, table);
        if (!await DesignReview.ShowAsync(shell, Describe(session, table, users ?? [], canUndo) with { Question = () => DesignChange.CanChangeAsync(shell, session, item) }))
        {
            return;
        }

        await DesignChange.ShowAsync(shell, session, item, item);
        var hint = canUndo && shell.Commands.Find(UndoCommand) is { } undo ? $" {undo.Title.TrimEnd('…')} brings them back." : string.Empty;
        shell.Work.Report($"Deleted all rows of {item.Name}.{hint}");
    }

    /// <summary>Describes the end of an entry.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <param name="plan">Steps and what they mean.</param>
    /// <returns>The dialog.</returns>
    private static ReviewRequest Describe(IDataSession session, CatalogItem item, DropPlan plan)
    {
        var kind = DesignText.Kind(item);
        return new(session, $"Delete {kind} {item.Name}?", $"Delete {kind}", plan.Steps)
        {
            Text = plan.Text,
            Warning = plan.Warning,
            IsDanger = true,
            TypeToConfirm = plan.LosesData ? item.Name : null,
            OtherText = plan.Everything is null ? string.Empty : "Also delete the views, references and default values that use it",
            OtherSteps = plan.Everything ?? [],
        };
    }

    /// <summary>Describes the end of all rows.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="users">Entries that use the table.</param>
    /// <param name="canUndo">Whether the rows can be restored.</param>
    /// <returns>The dialog.</returns>
    private static ReviewRequest Describe(IDataSession session, TableModel table, IReadOnlyList<DependentModel> users, bool canUndo)
    {
        var name = table.Item.Name;
        var references = DesignEdits.Without(users, static user => user.Kind is not DependencyKind.ForeignKey);
        var end = canUndo ? "You can take this back for 30 minutes." : "The rows are deleted for good.";
        return new(session, $"Delete all rows of {name}?", "Delete all rows", [RowRemoval.Write(session.Dialect, table)])
        {
            Text = $"{name} has {Counts.Rows(table)}. The table and its structure stay. {end}",
            Warning = references.Count == 0 ? string.Empty : $"Used by {Dependents.List(references)}. Depending on the reference, rows there are deleted too, or they stop the change.",
            IsDanger = true,
            TypeToConfirm = canUndo || table.Rows == 0 ? null : name,
            Run = (steps, progress, token) => RowRemoval.RunAsync(session, table, steps, progress, token),
        };
    }
}
