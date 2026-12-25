// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Imports files or pasted text into a table.</summary>
internal static class ImportDialog
{
    /// <summary>Height of the list of problems.</summary>
    private const double ListHeight = 280;

    /// <summary>Shows the dialog and opens the table after the import.</summary>
    /// <param name="target">Destination.</param>
    /// <param name="paths">Files that are already chosen.</param>
    /// <returns>Completion of the command.</returns>
    internal static async Task RunAsync(CommandTarget target, IReadOnlyList<string> paths)
    {
        var (shell, session) = (target.Shell, target.Source);
        using var view = ImportView.Create(shell, session, target.Item, paths);
        var opens = false;
        var open = Build.Action("Open separately", "Query the files without storing their rows", () =>
        {
            opens = true;
            shell.Dialogs.Dismiss();
        });
        var options = new DialogOptions { IsWide = true, Ready = view.Store.Ready, Start = view.Start, Extra = paths.Count == 0 ? [] : [open] };
        await StoreAsync(shell, $"Import into {session.Name}", "Import", view, view.Store, options, static plan => plan);
        if (opens)
        {
            await shell.Sources.OpenPathsAsync(paths);
        }
    }

    /// <summary>Shows a dialog that stores rows, and opens the table afterwards.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="title">Title of the dialog.</param>
    /// <param name="action">Name of the action.</param>
    /// <param name="body">Content of the dialog.</param>
    /// <param name="store">Destination inside the content.</param>
    /// <param name="options">Appearance of the dialog.</param>
    /// <param name="complete">Adds the definition of a new table.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task StoreAsync(AppShell shell, string title, string action, Control body, StorePanel store, DialogOptions options, Func<ImportPlan, ImportPlan> complete)
    {
        (ImportPlan Plan, ImportResult Result)? done = null;
        var asks = options with { Loss = "None of the rows is stored." };
        _ = await shell.Dialogs.ShowAsync(
            title,
            body,
            action,
            async (progress, token) =>
            {
                var plan = complete(store.CreatePlan());
                await Task.Run(() => CheckNameAsync(plan, token), token);
                await ConfirmAsync(shell, plan);
                done = (plan, await Task.Run(() => ImportRun.RunAsync(plan, progress, token), token));
            },
            asks);
        if (done is { } finished)
        {
            await FinishAsync(shell, finished.Plan, finished.Result);
        }
    }

    /// <summary>Asks before all rows of a table are removed.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="plan">Import.</param>
    /// <returns>Completion of the question.</returns>
    /// <exception cref="InputException">The user keeps the rows.</exception>
    private static async Task ConfirmAsync(AppShell shell, ImportPlan plan)
    {
        if (plan.Mode is not ImportMode.Replace)
        {
            return;
        }

        var rows = plan.Table?.Rows is { } count ? $"its {StatusText.Rows(count)}" : "all of its rows";
        if (!await shell.Dialogs.ConfirmAsync($"Replace the rows of {plan.Item.Name}?", $"This removes {rows} and stores the imported rows instead.", "Replace", true))
        {
            throw new InputException("Nothing was changed.");
        }
    }

    /// <summary>Refuses the name of an existing table before anything is read.</summary>
    /// <param name="plan">Import.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the check.</returns>
    /// <exception cref="InputException">The table exists.</exception>
    private static async Task CheckNameAsync(ImportPlan plan, CancellationToken cancellationToken)
    {
        if (plan.Mode is ImportMode.Create && await FindAsync(plan, cancellationToken).ConfigureAwait(false) is { } item)
        {
            throw new InputException($"'{item.Name}' already exists. Choose another name, or select \"Existing table\".");
        }
    }

    /// <summary>Looks for the table of an import in the catalog.</summary>
    /// <param name="plan">Import.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The table as the catalog names it, or null.</returns>
    private static async Task<CatalogItem?> FindAsync(ImportPlan plan, CancellationToken cancellationToken)
    {
        await foreach (var item in RelationList.ReadAsync(plan.Session, null, cancellationToken).ConfigureAwait(false))
        {
            if (RelationList.IsIn(plan.Session, item, plan.Item.Schema) && item.Name.Equals(plan.Item.Name, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>Finds the table that was filled as the explorer names it, so that both open the same page. The explorer does not know it while the entries of its source are hidden.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="plan">Import.</param>
    /// <returns>The table.</returns>
    private static async Task<CatalogItem> FindFilledAsync(AppShell shell, ImportPlan plan)
    {
        if (shell.Explorer.FindTable(plan.Session, plan.Item.Name, plan.Item.Schema) is { } item)
        {
            return item;
        }

        try
        {
            return await Task.Run(() => FindAsync(plan, CancellationToken.None)) ?? plan.Item;
        }
        catch (Exception)
        {
            // The rows are stored. The page tells why it cannot be read.
            return plan.Item;
        }
    }

    /// <summary>Shows the stored rows and the ones that were left out.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="plan">Import.</param>
    /// <param name="result">Outcome.</param>
    /// <returns>Completion of the command.</returns>
    private static async Task FinishAsync(AppShell shell, ImportPlan plan, ImportResult result)
    {
        await OpenTables.RefreshAsync(shell, plan.Session);
        await shell.RefreshAsync(plan.Session);
        shell.Work.Report($"Stored {StatusText.Rows(result.Stored)} in {plan.Item.Name}{(result.Rejected == 0 ? string.Empty : $", {StatusText.Rows(result.Rejected)} left out")}");

        // Whoever types in another page already keeps it, and finds the table in the explorer.
        if (!shell.Steps.IsLate && await FindFilledAsync(shell, plan) is var item && !shell.Steps.IsLate)
        {
            await shell.OpenAsync(plan.Session, item);
        }

        if (result.Rejected != 0)
        {
            await ShowProblemsAsync(shell, result);
        }
    }

    /// <summary>Lists the rows that were left out.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="result">Outcome.</param>
    /// <returns>Completion of the dialog.</returns>
    private static async Task ShowProblemsAsync(AppShell shell, ImportResult result)
    {
        using var rows = new RowList("Row", "Column", "Value", "Reason");
        rows.Replace(Array.ConvertAll([.. result.Problems], static problem => new object?[] { problem.Row, problem.Column, problem.Value, problem.Reason }));
        using var panel = GridPanel.Create(shell.Work.Report);
        panel.Height = ListHeight;
        AutomationProperties.SetName(panel.Grid, "Rows that were left out");
        panel.Grid.Show(rows);
        var body = new StackPanel { Spacing = Build.Gap };
        body.Children.Add(Build.Text(result.Rejected > result.Problems.Count
            ? $"{StatusText.Rows(result.Stored)} stored, {StatusText.Rows(result.Rejected)} left out. The first {result.Problems.Count:N0} are listed."
            : $"{StatusText.Rows(result.Stored)} stored, {StatusText.Rows(result.Rejected)} left out."));
        body.Children.Add(panel);
        var copy = Build.Action("Copy list", "Copy the rows with their problems", () => CopyAsync().Watch());
        _ = await shell.Dialogs.ShowAsync("Rows that were left out", body, null, null, new DialogOptions { IsWide = true, StartsOnClose = true, Extra = [copy] });

        async Task CopyAsync()
        {
            if (TopLevel.GetTopLevel(shell.Dialogs)?.Clipboard is not { } clipboard)
            {
                return;
            }

            await clipboard.SetTextAsync(string.Join(Environment.NewLine, Array.ConvertAll([.. result.Problems], static problem => problem.Text)));
            shell.Work.Report("Copied the list");
        }
    }
}
