// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Actions on lists of tables and indexes, which work for every engine.</summary>
internal static class TableActions
{
    /// <summary>Gets the action that opens the page of the table in a row.</summary>
    internal static AdminAction Open { get; } = new("Open table", "Show the rows and structure of this table", OpenAsync)
    {
        IsDefault = true,
        Applies = static row => row.Text(AdminNames.Table).Length != 0,
    };

    /// <summary>Gets the action that removes the index in a row after asking. The index of a key belongs to its table and cannot be removed on its own.</summary>
    internal static AdminAction DropIndex { get; } =
        new("Remove index…", "Delete this index. The rows stay", DropIndexAsync) { Applies = IsRemovable };

    /// <summary>Creates the catalog entry of the table in a row.</summary>
    /// <param name="row">Row with a table and, for most engines, a schema.</param>
    /// <returns>The entry.</returns>
    internal static CatalogItem TableOf(AdminRow row) => new(CatalogKind.Table, row.Text(AdminNames.Table), row.Text(AdminNames.Schema) is { Length: > 0 } schema ? schema : null);

    /// <summary>Lists tables for a selector.</summary>
    /// <param name="table">List with a table and, for most engines, a schema.</param>
    /// <returns>Choices whose values are catalog entries.</returns>
    internal static IReadOnlyList<FormChoice> Choices(AdminTable table)
    {
        var choices = new FormChoice[table.Rows.Length];
        for (var index = 0; index < choices.Length; index++)
        {
            var item = TableOf(table.Row(index));
            choices[index] = new(item.Schema is null ? item.Name : $"{item.Schema}.{item.Name}", item);
        }

        return choices;
    }

    /// <summary>Reports whether an index can be removed. Lists of advice contain only such indexes and do not name their origin.</summary>
    /// <param name="row">Row.</param>
    /// <returns>Whether it can.</returns>
    private static bool IsRemovable(AdminRow row) => row.Text(AdminNames.Index).Length != 0 && row.Text(AdminNames.Origin) is "" or AdminNames.OwnIndex;

    /// <summary>Opens a table.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the command.</returns>
    private static Task OpenAsync(AdminTarget target)
    {
        var item = TableOf(target.Row);
        var shell = target.Shell;
        if (shell.OpenTable(target.Context.Session, item) is not null)
        {
            return Task.CompletedTask;
        }

        // Without a page for tables, the query that opens on Enter in the explorer shows the rows.
        var command = new CommandTarget(shell, target.Context.Session, item);
        return shell.Commands.First(CommandPlaces.Activate, command) is { } open ? shell.Commands.RunAsync(open, command) : Task.CompletedTask;
    }

    /// <summary>Asks and removes an index.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task DropIndexAsync(AdminTarget target)
    {
        var row = target.Row;
        var name = row.Text(AdminNames.Index);
        var table = TableOf(row);
        var session = target.Context.Session;
        var step = session.Dialect.Drop(new(CatalogKind.Index, name, table.Schema) { Owner = table.Name });
        var text = $"The index of table {table.Name} is deleted. Queries that use it can become slower. This statement runs:{Environment.NewLine}{Environment.NewLine}{step.Sql};";
        if (!await target.Shell.Dialogs.ConfirmAsync($"Remove index {name}?", text, "Remove index", true)
            || !await AdminWork.ExecuteAsync(target.Shell, session, $"Removing index {name}", [step.Sql], $"Index {name} was removed."))
        {
            return;
        }

        target.Refresh();
        await target.Shell.RefreshAsync(session);
    }
}
