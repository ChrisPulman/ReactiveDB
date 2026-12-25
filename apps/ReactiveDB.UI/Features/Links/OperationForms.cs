// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Links;

/// <summary>Creates, changes and tests the operations of a shared database.</summary>
internal static class OperationForms
{
    /// <summary>Field with the starting point.</summary>
    private const string FromField = "from";

    /// <summary>Field that chooses a query or a command.</summary>
    private const string KindField = "kind";

    /// <summary>Name field.</summary>
    private const string NameField = "name";

    /// <summary>SQL field.</summary>
    private const string SqlField = "sql";

    /// <summary>Description field.</summary>
    private const string DescriptionField = "description";

    /// <summary>Row limit field.</summary>
    private const string RowsField = "rows";

    /// <summary>Time limit field.</summary>
    private const string SecondsField = "seconds";

    /// <summary>Field that makes the operation available.</summary>
    private const string EnabledField = "enabled";

    /// <summary>Height of the rows in a test.</summary>
    private const double TestHeight = 320;

    /// <summary>Shows the form of a new or existing operation.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="existing">Operation to change, or null for a new one.</param>
    /// <param name="start">Name and SQL from which a new operation starts, or null to offer tables and open queries.</param>
    /// <returns>The saved operation, or null.</returns>
    internal static async Task<SharedOperation?> EditAsync(ShareScope scope, SharedOperation? existing, OperationStart? start = null)
    {
        var fields = new List<FormField>();
        var first = existing ?? Create(scope, start);
        if (existing is null && start is null)
        {
            var (succeeded, starts) = await scope.Shell.Work.RunAsync($"Reading the tables of {scope.Name}", token => StartsAsync(scope, token));
            if (!succeeded)
            {
                return null;
            }

            fields.Add(FormField.Choice(FromField, "Start with", [.. starts!, .. Open(scope)]));
        }

        fields.AddRange(Fields(scope, existing, first));
        var form = new FormSpec(existing is null ? $"Share an operation of {scope.Name}" : $"Change {existing.Name}", "Save", fields)
        {
            IsWide = true,
            Submit = async (values, progress, token) =>
            {
                progress.Report(new("Checking the SQL"));
                var operation = Read(values);
                if (!operation.IsCommand)
                {
                    operation = operation with { Columns = await LinkCheck.ColumnsAsync(scope.Database.Session, operation.Sql, token).ConfigureAwait(false) };
                }

                await scope.Database.UpdateAsync(current => current.With(existing?.Name, operation)).ConfigureAwait(false);
            },
        };
        if (await FormDialog.ShowAsync(scope.Shell, form) is not { } submitted)
        {
            return null;
        }

        var saved = Read(submitted);
        scope.Shell.Work.Report(saved.IsCommand ? $"{saved.Name} was saved. Test it before others use it." : $"{saved.Name} was saved.");
        return saved;
    }

    /// <summary>Runs an operation here as a client would, and shows the answer. A command is undone.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="operation">Operation.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task TestAsync(ShareScope scope, SharedOperation operation)
    {
        var (started, inputs) = (System.Diagnostics.Stopwatch.GetTimestamp(), scope.Shell.Inputs);
        var session = scope.Database.Session;
        if (operation.IsCommand)
        {
            var (tried, affected) = await TryAsync(scope, operation, token => LinkRunner.TryAsync(session, operation.Sql, token));
            if (tried)
            {
                await scope.Shell.Dialogs.MessageAsync(
                    $"{operation.Name} works",
                    $"It would change {StatusText.Rows(affected)}. The test took {StatusText.Duration(System.Diagnostics.Stopwatch.GetElapsedTime(started))} and was undone, so nothing has changed.",
                    scope.Shell.Interrupts(inputs));
            }

            return;
        }

        var (succeeded, answer) = await TryAsync(scope, operation, async token =>
        {
            var result = await LinkRunner.RunAsync(session, operation, token).ConfigureAwait(false);
            var read = LinkResponse.Read(operation.Name, result.Data.ToArray(), operation.Columns, token).Rows!;
            var rows = await read.Rows.ToArrayAsync(token).ConfigureAwait(false);
            return (Result: result, Columns: read.Columns.Current, Rows: rows);
        });
        if (!succeeded)
        {
            return;
        }

        var size = StatusText.Size(answer.Result.Data.Length);
        var time = StatusText.Duration(System.Diagnostics.Stopwatch.GetElapsedTime(started));
        var limit = answer.Result.IsLimited ? $" The limit of {StatusText.Rows(operation.Rows)} left out further rows." : string.Empty;
        await ShowRowsAsync(scope, $"{operation.Name} works", $"A client receives {StatusText.Rows(answer.Result.Rows)}, {size} of at most 1 MiB, in {time}.{limit}", answer.Columns, answer.Rows);
    }

    /// <summary>Turns an operation on or off.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="operation">Operation.</param>
    /// <returns>Completion of the change.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task SwitchAsync(ShareScope scope, SharedOperation operation) => scope.UpdateAsync(
        $"Changing {operation.Name}",
        operation.IsEnabled ? $"{operation.Name} is turned off. Clients cannot run it." : $"{operation.Name} is turned on.",
        current => current.With(operation.Name, operation with { IsEnabled = !operation.IsEnabled }));

    /// <summary>Removes an operation after asking.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="operation">Operation.</param>
    /// <returns>Completion of the change.</returns>
    internal static async Task RemoveAsync(ShareScope scope, SharedOperation operation)
    {
        const string text = "Clients cannot run it any more. The tables of the database do not change. To pause it, turn it off instead.";
        if (await scope.Shell.Dialogs.ConfirmAsync($"Remove {operation.Name}?", text, "Remove operation", true))
        {
            await scope.UpdateAsync($"Removing {operation.Name}", $"{operation.Name} was removed.", current => current.Without(operation.Name));
        }
    }

    /// <summary>Runs a test within the time limit of its operation. The database stays open meanwhile.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="scope">Database.</param>
    /// <param name="operation">Operation.</param>
    /// <param name="test">Test for a worker thread.</param>
    /// <returns>Whether the test succeeded, and its result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<(bool Succeeded, T? Result)> TryAsync<T>(ShareScope scope, SharedOperation operation, Func<CancellationToken, Task<T>> test) =>
        scope.Shell.Work.RunAsync(new($"Testing {operation.Name}", scope.Database.Session), async (_, token) =>
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(operation.Seconds));
            try
            {
                return await test(limit.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException error) when (!token.IsCancellationRequested)
            {
                var seconds = StatusText.Count(operation.Seconds, "second");
                throw new InvalidOperationException($"{operation.Name} took longer than its limit of {seconds}, so clients receive no answer. Raise the limit, or let the operation do less.", error);
            }
        });

    /// <summary>Shows rows in a dialog.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="title">Title.</param>
    /// <param name="text">Text above the rows.</param>
    /// <param name="columns">Column names.</param>
    /// <param name="rows">Rows.</param>
    /// <returns>Completion of the dialog.</returns>
    private static async Task ShowRowsAsync(ShareScope scope, string title, string text, string[] columns, object?[][] rows)
    {
        using var list = new RowList(columns);
        list.Replace(rows);
        using var panel = GridPanel.Create(scope.Shell.Work.Report);
        panel.Height = TestHeight;
        AutomationProperties.SetName(panel.Grid, "Rows");
        panel.Grid.Show(list);
        var body = new StackPanel { Spacing = Build.Gap };
        body.Children.Add(Build.Text(text));
        body.Children.Add(panel);
        _ = await scope.Shell.Dialogs.ShowAsync(title, body, null, null, new() { IsWide = true });
    }

    /// <summary>Creates the first values of a new operation.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="start">Name and SQL, or null.</param>
    /// <returns>The operation.</returns>
    private static SharedOperation Create(ShareScope scope, OperationStart? start) => start is null
        ? new(string.Empty, string.Empty, false)
        : new(LinkCheck.Suggest(start.Name, scope.Definition.Operations), start.Sql, start.Sql.Length > 0 && !SqlScript.IsReadOnly(start.Sql));

    /// <summary>Lists the tables from which an operation can start.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The choices.</returns>
    private static async Task<List<FormChoice>> StartsAsync(ShareScope scope, CancellationToken cancellationToken)
    {
        List<FormChoice> choices = [new("SQL that you type", new OperationStart(string.Empty, string.Empty))];
        foreach (var (name, item) in await ShareTables.ReadAsync(scope.Database.Session, cancellationToken).ConfigureAwait(false))
        {
            choices.Add(new($"Rows of {name}", new OperationStart(item.Name, scope.Database.Session.SelectSql(item).TrimEnd().TrimEnd(';'))));
        }

        return choices;
    }

    /// <summary>Lists the open queries of the database.</summary>
    /// <param name="scope">Database.</param>
    /// <returns>The choices.</returns>
    private static List<FormChoice> Open(ShareScope scope)
    {
        var choices = new List<FormChoice>();
        foreach (var page in scope.Shell.Pages.Items)
        {
            if (page.Session == scope.Database.Session && OperationStart.Of(page) is { Sql.Length: > 0 } start && page.Item is null)
            {
                choices.Add(new($"Query in the page {page.Title.Value.Text}", start));
            }
        }

        return choices;
    }

    /// <summary>Describes the form.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="existing">Operation to change, or null.</param>
    /// <param name="first">First values.</param>
    /// <returns>The fields.</returns>
    private static FormField[] Fields(ShareScope scope, SharedOperation? existing, SharedOperation first) =>
    [
        FormField.Choice(KindField, "Kind", new("Query: returns rows", false), new("Command: changes the database", true)) with { Default = first.IsCommand },
        FormField.Text(NameField, "Name", first.Name) with
        {
            IsRequired = true,
            Placeholder = "orders.list",
            Help = "Clients ask for this name.",
            Suggest = values => values.Choice<OperationStart>(FromField) is { Name.Length: > 0 } start ? LinkCheck.Suggest(start.Name, scope.Definition.Operations) : first.Name,
            Validate = values => LinkCheck.Name(values.Text(NameField), existing?.Name, scope.Definition.Operations),
        },
        FormField.MultiLine(SqlField, "SQL", first.Sql) with
        {
            IsRequired = true,
            Help = "Clients never see it and cannot change it. Several statements of a command succeed or fail together.",
            Suggest = values => values.Choice<OperationStart>(FromField)?.Sql ?? first.Sql,
            Validate = static values => LinkCheck.Sql(values.Text(SqlField), values[KindField] is true),
        },
        FormField.Text(DescriptionField, "Description", first.Description) with { Help = "Tells clients what the operation does and which fixed values it uses." },
        FormField.Number(RowsField, "Largest number of rows", first.Rows) with
        {
            IsRequired = true,
            IsWhole = true,
            Minimum = 1,
            Maximum = SharedOperation.MaximumRows,
            Help = "Further rows are left out. One answer holds at most 1 MiB, and a larger one fails.",
            IsVisible = static values => values[KindField] is not true,
        },
        FormField.Number(SecondsField, "Time limit in seconds", first.Seconds) with { IsRequired = true, IsWhole = true, Minimum = 1, Maximum = SharedOperation.MaximumSeconds },
        FormField.Check(EnabledField, "Clients can run it", first.IsEnabled),
    ];

    /// <summary>Reads the form.</summary>
    /// <param name="values">Submitted values.</param>
    /// <returns>The operation without its columns.</returns>
    private static SharedOperation Read(FormValues values) =>
        new(values.Text(NameField), values.Text(SqlField).TrimEnd().TrimEnd(';'), values[KindField] is true, values.Text(DescriptionField))
        {
            Rows = (int)values.Whole(RowsField, SharedOperation.DefaultRows),
            Seconds = (int)values.Whole(SecondsField, SharedOperation.DefaultSeconds),
            IsEnabled = values.Flag(EnabledField),
        };
}
