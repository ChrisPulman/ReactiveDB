// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Asks which maintenance to run on a table or on the whole database, and runs it.</summary>
internal static class MaintainForm
{
    /// <summary>Field of the task.</summary>
    private const string TaskField = "task";

    /// <summary>Field of the table.</summary>
    private const string TableField = "table";

    /// <summary>Asks and runs the maintenance.</summary>
    /// <param name="target">Source, or one of its tables.</param>
    /// <returns>Completion of the work.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, (ProviderSession)target.Source);
        var tasks = MaintenanceTask.For(session);
        var relation = target.Relation is { } item ? session.Dialect.Relation(item) : string.Empty;
        var (succeeded, tables) = await shell.Work.RunAsync($"Reading the tables of {session.Name}", token => TablesAsync(session, token));
        if (!succeeded)
        {
            return;
        }

        List<FormChoice> choices = [new("Whole database", string.Empty)];
        choices.AddRange(tables!.ConvertAll(static table => new FormChoice(table.Name, table.Sql)));
        var names = tables.ConvertAll(static table => table.Sql);
        var usable = relation.Length == 0 ? new List<MaintenanceTask>(tasks) : FindForTables(tasks);
        var spec = new FormSpec(
            $"Maintain {session.Name}",
            "Run",
            [
                FormField.Choice(TaskField, "Work", ToChoices(usable)),
                .. usable.ConvertAll(static task => FormField.Note(task.Text) with { IsVisible = values => values.Choice<MaintenanceTask>(TaskField) == task }),
                FormField.Choice(TableField, AdminNames.Table, [.. choices]) with { Default = relation, IsVisible = static values => values.Choice<MaintenanceTask>(TaskField)?.Table is not null },
            ])
        {
            Session = session,
            Reserves = session,
            Sql = values => $"{string.Join($";{Environment.NewLine}", Write(values, names))};",
            Validate = values => values.Choice<MaintenanceTask>(TaskField) is { Database: null } && values.Text(TableField).Length == 0 && names.Count == 0 ? "This database has no tables." : null,
        };
        if (await FormDialog.ShowAsync(shell, spec) is not { } values)
        {
            return;
        }

        var title = values.Choice<MaintenanceTask>(TaskField)!.Title;
        var place = values.Text(TableField) is { Length: > 0 } table ? table : session.Name;
        _ = await AdminWork.ExecuteAsync(shell, session, $"{title}: {place}", Write(values, names), $"{title} has finished on {place}.");
    }

    /// <summary>Updates the statistics of every table.</summary>
    /// <param name="target">Source.</param>
    /// <returns>Whether they were updated.</returns>
    internal static async Task<bool> UpdateStatisticsAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, (ProviderSession)target.Source);
        var task = MaintenanceTask.Statistics(session);
        List<(string Name, string Sql)>? tables = [];
        if (task.Database is null)
        {
            (_, tables) = await shell.Work.RunAsync($"Reading the tables of {session.Name}", token => TablesAsync(session, token));
        }

        if (tables is null)
        {
            return false;
        }

        if (task.Database is null && tables.Count == 0)
        {
            shell.Work.Report($"{session.Name} has no tables.");
            return false;
        }

        var sql = task.Write(string.Empty, tables.ConvertAll(static table => table.Sql));
        return await AdminWork.ExecuteAsync(shell, session, $"Updating the statistics of {session.Name}", sql, $"The statistics of {session.Name} are up to date.", false);
    }

    /// <summary>Writes the statements of the form.</summary>
    /// <param name="values">Form values.</param>
    /// <param name="tables">Every table.</param>
    /// <returns>The statements.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static List<string> Write(FormValues values, List<string> tables) => values.Choice<MaintenanceTask>(TaskField)!.Write(values.Text(TableField), tables);

    /// <summary>Leaves out the tasks that work on the whole database only.</summary>
    /// <param name="tasks">Tasks.</param>
    /// <returns>Tasks for tables.</returns>
    private static List<MaintenanceTask> FindForTables(IReadOnlyList<MaintenanceTask> tasks)
    {
        var usable = new List<MaintenanceTask>();
        foreach (var task in tasks)
        {
            if (task.Table is not null)
            {
                usable.Add(task);
            }
        }

        return usable;
    }

    /// <summary>Offers tasks.</summary>
    /// <param name="tasks">Tasks.</param>
    /// <returns>Choices.</returns>
    private static FormChoice[] ToChoices(List<MaintenanceTask> tasks) => [.. tasks.ConvertAll(static task => new FormChoice(task.Title, task))];

    /// <summary>Reads the tables.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Display names and quoted names.</returns>
    private static async Task<List<(string Name, string Sql)>> TablesAsync(ProviderSession session, CancellationToken cancellationToken)
    {
        var table = await ServerQueries.For(session).Tables.ReadAsync(session, cancellationToken).ConfigureAwait(false);
        var tables = new List<(string Name, string Sql)>(table.Rows.Length);
        foreach (var choice in TableActions.Choices(table))
        {
            tables.Add((choice.Text, session.Dialect.Relation((CatalogItem)choice.Result)));
        }

        return tables;
    }
}
