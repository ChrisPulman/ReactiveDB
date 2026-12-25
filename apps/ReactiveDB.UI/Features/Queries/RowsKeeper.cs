// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Stored;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>Stores the rows of a query as a table of any writable source, or its text as a view.</summary>
/// <param name="shell">Application.</param>
internal sealed class RowsKeeper(AppShell shell)
{
    /// <summary>Field of the destination.</summary>
    private const string Target = "target";

    /// <summary>Field of the schema.</summary>
    private const string Schema = "schema";

    /// <summary>Field of the name.</summary>
    private const string Name = "name";

    /// <summary>First choice of the schema.</summary>
    private const string DefaultSchema = "Default schema";

    /// <summary>Position of the commands after those that store the text.</summary>
    private const int MenuOrder = 25;

    /// <summary>Explains what the commands need.</summary>
    private const string Missing = "Run a query that returns rows first.";

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var keeper = new RowsKeeper(shell);
        shell.Commands.Register(
            new AppCommand("save-as-table", "Save rows as a table…", CommandGroup.Query, keeper.SaveTableAsync)
            {
                Order = MenuOrder,
                Tip = "Store every row of the query in a new table of this or another database",
                Applies = static target => target.Offer is { Session: not LinkSession },
                Requirement = Missing,
                Places = CommandPlaces.EditorMenu | CommandPlaces.PageMenu,
            },
            new AppCommand("save-as-view", "Save as a view…", CommandGroup.Query, keeper.SaveViewAsync)
            {
                Order = MenuOrder,
                Tip = "Store the query, so that the view always shows the present rows",
                Applies = static target => target.Offer is { } offer && CanDesign(offer.Session),
                Requirement = "Open a query on a database that can be changed first.",
                Places = CommandPlaces.EditorMenu | CommandPlaces.PageMenu,
            });
    }

    /// <summary>Reports whether views and tables can be created with SQL.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it can be changed.</returns>
    private static bool CanDesign(IDataSession session) => session.CanImport && (session.Dialect.Features & DialectFeatures.Design) != 0;

    /// <summary>Names the rows for the user.</summary>
    /// <param name="command">Page with rows.</param>
    /// <param name="offer">Rows.</param>
    /// <returns>The name of their table or page.</returns>
    private static string NameOf(CommandTarget command, RowsOffer offer) => offer.Relation?.Name ?? command.Page?.Title.Value.Text ?? offer.Name;

    /// <summary>Describes the name of a new entry.</summary>
    /// <param name="label">Label.</param>
    /// <param name="source">Name of the query or table.</param>
    /// <param name="target">Finds the destination in the values.</param>
    /// <returns>The field.</returns>
    private static FormField NameField(string label, string source, Func<FormValues, IDataSession> target) => FormField.Text(Name, label) with
    {
        IsRequired = true,
        Suggest = _ => $"{SqlName.Simple(Path.GetFileNameWithoutExtension(source), "query").ToLowerInvariant()}_rows",
        Validate = values => target(values) is NativeSession && !SqlName.IsSimple(values.Text(Name)) ? "Use letters, digits and underscores for the name." : null,
    };

    /// <summary>Describes the schema of a new entry.</summary>
    /// <param name="target">Finds the destination in the values.</param>
    /// <returns>The field, which is hidden for sources without schemas.</returns>
    private static FormField SchemaField(Func<FormValues, IDataSession> target) => FormField.Choice(Schema, "Schema") with
    {
        DependsOn = [Target],
        IsVisible = values => (target(values).Dialect.Features & DialectFeatures.Schemas) != 0,
        Load = async (values, _) =>
        {
            var names = await SourceNames.Of(target(values)).ReadAsync().ConfigureAwait(false);
            List<FormChoice> choices = [new(DefaultSchema, string.Empty)];
            foreach (var schema in names.Schemas)
            {
                if (schema is { Database: null, IsReadOnly: false })
                {
                    choices.Add(new(schema.Name, schema.Name));
                }
            }

            return choices;
        },
    };

    /// <summary>Reads the new entry from the values of a form.</summary>
    /// <param name="target">Destination.</param>
    /// <param name="values">Values.</param>
    /// <returns>The entry.</returns>
    private static NewTable Read(IDataSession target, FormValues values) => new(target, values.Text(Name).Trim(), values.Choice<string>(Schema) is { Length: > 0 } schema ? schema : null);

    /// <summary>Runs a statement and returns the rows that it changed.</summary>
    /// <param name="channel">Execution scope.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="token">Stops the statement.</param>
    /// <returns>The number of rows, or zero when it is unknown.</returns>
    private static async Task<long> ExecuteAsync(IQueryChannel channel, string sql, CancellationToken token)
    {
        long affected = 0;
        await foreach (var result in channel.ExecuteAsync(sql, ExecutionOptions.Everything, token).ConfigureAwait(false))
        {
            affected = Math.Max(affected, result.Affected);
        }

        return affected;
    }

    /// <summary>Works in the scope of an editor, which must not run a script at the same time.</summary>
    /// <param name="page">Editor.</param>
    /// <param name="work">Work.</param>
    /// <param name="token">Stops the work.</param>
    /// <returns>The number of rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<long> UseAsync(QueryPage page, Func<IQueryChannel, CancellationToken, Task<long>> work, CancellationToken token) => page.Query.UseAsync(async (channel, closing) =>
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token, closing);
        return await work(channel, stop.Token).ConfigureAwait(false);
    });

    /// <summary>Runs a statement in the scope of the editor, so that its schema and temporary tables are known.</summary>
    /// <param name="command">Page.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="token">Stops the statement.</param>
    /// <returns>The number of stored rows, or zero when it is unknown.</returns>
    private static async Task<long> RunAsync(CommandTarget command, string sql, CancellationToken token)
    {
        if (command.Page is QueryPage page)
        {
            return await UseAsync(page, (scope, stop) => ExecuteAsync(scope, sql, stop), token).ConfigureAwait(false);
        }

        var channel = command.Source.OpenChannel();
        await using var owned = channel.ConfigureAwait(false);
        return await ExecuteAsync(channel, sql, token).ConfigureAwait(false);
    }

    /// <summary>Asks for a name and stores every row in a new table.</summary>
    /// <param name="command">Page with rows.</param>
    /// <returns>Completion of the work.</returns>
    private async Task SaveTableAsync(CommandTarget command)
    {
        var offer = command.Offer!;
        var targets = Targets(offer.Session);
        if (targets.Count == 0)
        {
            shell.Work.Report("Open or create a database first. None of the open sources can store a new table.");
            return;
        }

        var query = offer.Parameters is { Count: > 0 } ? null : NewTable.QueryOf(CodeSyntax.For(offer.Session), offer.Sql);
        long stored = 0;
        var name = NameOf(command, offer);
        var form = new FormSpec($"Save the rows of {name} as a table", "Create table", [
            FormField.Choice(Target, "Database", [.. targets.ConvertAll(static session => new FormChoice(session.Name, session, session.Location))]),
            SchemaField(TargetOf),
            NameField("Table", name, TargetOf),
        ])
        {
            Start = Name,
            Loss = WorkRequest.Repeat,
            Text = "All rows are stored, also those that the row limit does not show. A failure leaves no table.",
            Sql = values => ScriptFor(values) ?? throw new InputException($"The rows are copied to {TargetOf(values).Name}, and their types become its columns."),
            Submit = async (values, progress, token) => stored = ScriptFor(values) is { } script
                ? await RunAsync(command, script, token).ConfigureAwait(false)
                : await CopyAsync(command, offer, Read(TargetOf(values), values), new RowProgress(progress), token).ConfigureAwait(false),
        };
        if (await FormDialog.ShowAsync(shell, form) is not { } submitted)
        {
            return;
        }

        var target = TargetOf(submitted);
        var table = Read(target, submitted).Item;
        await ShowAsync(target, table);
        shell.Work.Report(stored == 0 ? $"Created the table {table.Name} in {target.Name}." : $"Stored {StatusText.Rows(stored)} in {table.Name} of {target.Name}.");

        IDataSession TargetOf(FormValues values) => values.Choice<IDataSession>(Target) ?? targets[0];

        string? ScriptFor(FormValues values) => query is not null && ReferenceEquals(TargetOf(values), offer.Session) ? Read(offer.Session, values).Script(query) : null;
    }

    /// <summary>Asks for a name and creates a view from the query.</summary>
    /// <param name="command">Page with a query.</param>
    /// <returns>Completion of the work.</returns>
    private async Task SaveViewAsync(CommandTarget command)
    {
        var offer = command.Offer!;
        var session = offer.Session;
        if (offer.Parameters is { Count: > 0 } || NewTable.QueryOf(CodeSyntax.For(session), offer.Sql) is not { } query)
        {
            shell.Work.Report("A view needs one SELECT statement without parameters.");
            return;
        }

        var name = NameOf(command, offer);
        var form = new FormSpec($"Save {name} as a view", "Create view", [SchemaField(_ => session), NameField("View", name, _ => session)])
        {
            Sql = values => Read(session, values).ViewScript(query),
            Start = Name,
            Session = session,
            Loss = WorkRequest.Repeat,
            Submit = (values, _, token) => RunAsync(command, Read(session, values).ViewScript(query), token),
        };
        if (await FormDialog.ShowAsync(shell, form) is not { } submitted)
        {
            return;
        }

        var view = Read(session, submitted).Item with { Kind = CatalogKind.View };
        await ShowAsync(session, view);
        shell.Work.Report($"Created the view {view.Name} in {session.Name}.");
    }

    /// <summary>Lists the sources that can store a table, the source of the rows first.</summary>
    /// <param name="source">Source of the rows.</param>
    /// <returns>The sources.</returns>
    private List<IDataSession> Targets(IDataSession source)
    {
        var targets = new List<IDataSession>();
        foreach (var session in shell.Sources.Items)
        {
            if (session.CanImport)
            {
                targets.Insert(ReferenceEquals(session, source) ? 0 : targets.Count, session);
            }
        }

        return targets;
    }

    /// <summary>Copies the rows to another source.</summary>
    /// <param name="command">Page.</param>
    /// <param name="offer">Rows.</param>
    /// <param name="table">Destination.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="token">Undoes the work.</param>
    /// <returns>The number of stored rows.</returns>
    private async Task<long> CopyAsync(CommandTarget command, RowsOffer offer, NewTable table, IProgress<long> progress, CancellationToken token)
    {
        if (command.Page is QueryPage page)
        {
            return await UseAsync(page, (scope, stop) => CopyAsync(scope, offer, table, progress, stop), token).ConfigureAwait(false);
        }

        var channel = offer.Session.OpenChannel();
        await using var owned = channel.ConfigureAwait(false);
        return await CopyAsync(channel, offer, table, progress, token).ConfigureAwait(false);
    }

    /// <summary>Stores the received rows, or runs the query again and stores its rows. They are read completely first, because some sources cannot write while they are read.</summary>
    /// <param name="channel">Execution scope.</param>
    /// <param name="offer">Query.</param>
    /// <param name="table">Destination.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="token">Undoes the work.</param>
    /// <returns>The number of stored rows.</returns>
    /// <exception cref="InputException">The query failed or returned no rows.</exception>
    private async Task<long> CopyAsync(IQueryChannel channel, RowsOffer offer, NewTable table, IProgress<long> progress, CancellationToken token)
    {
        if (offer is { IsComplete: true, Rows: { } received })
        {
            try
            {
                return await table.StoreAsync(received, progress, token).ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                // A query that repeats itself after changes replaced the rows while the form was open.
            }
        }

        await using var run = new QueryRun(channel, offer.Sql, new(0, offer.Parameters), QueryPage.CreateStorage(shell));
        await using var stop = token.Register(run.Cancel);
        await run.Completion.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (run.Error is { } error)
        {
            throw new InputException(error);
        }

        return await table.StoreAsync(run.CompleteRows(), progress, token).ConfigureAwait(false);
    }

    /// <summary>Refreshes a source and opens the new entry.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">New entry.</param>
    /// <returns>Completion of the refresh.</returns>
    private async Task ShowAsync(IDataSession session, CatalogItem item)
    {
        await shell.RefreshAsync(session);
        await shell.OpenAsync(session, item);
    }
}
