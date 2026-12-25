// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Features.Tables;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Copies several tables, or a whole database, from one open source to another.</summary>
internal static class CopyTablesDialog
{
    /// <summary>Field with the destination.</summary>
    private const string Target = "target";

    /// <summary>Schema field.</summary>
    private const string Schema = "schema";

    /// <summary>Field with the chosen tables.</summary>
    private const string Tables = "tables";

    /// <summary>Field with the treatment of existing tables.</summary>
    private const string Existing = "existing";

    /// <summary>Field that keeps keys and indexes.</summary>
    private const string Keys = "keys";

    /// <summary>Field that leaves damaged rows out.</summary>
    private const string Errors = "errors";

    /// <summary>Word that is counted in messages.</summary>
    private const string Table = "table";

    /// <summary>Names in the question about existing tables.</summary>
    private const int ShownNames = 8;

    /// <summary>Copies the tables in the order of their references.</summary>
    /// <param name="target">Source, schema or folder with the tables.</param>
    /// <param name="destination">Source that is offered first as the destination, or null for any.</param>
    /// <returns>Completion of the command.</returns>
    internal static async Task RunAsync(CommandTarget target, IDataSession? destination = null)
    {
        var (shell, source) = (target.Shell, target.Source);
        var sessions = CopyDialog.Destinations(shell, source);
        if (destination is not null && sessions.Remove(destination))
        {
            sessions.Insert(0, destination);
        }

        if (sessions.Count == 0 || (ReferenceEquals(sessions[0], source) && !HasSchemas(source)))
        {
            const string advice = "The tables can be copied to any other open source. Open or create a database, or connect to a server, and start the copy again.";
            await shell.Dialogs.MessageAsync("Open the destination first", advice);
            return;
        }

        var relations = new Dictionary<string, CatalogItem>(StringComparer.Ordinal);
        var form = new FormSpec($"Copy tables of {target.Name}", "Copy", Fields(sessions, source, target.Item, relations))
        {
            Submit = async (values, _, token) =>
            {
                await CopyRun.CheckAsync(Describe(values, source, relations), token).ConfigureAwait(false);

                // A source that ends a canceled read as usual must not start the copy.
                token.ThrowIfCancellationRequested();
            },
        };
        if (await FormDialog.ShowAsync(shell, form) is not { } values)
        {
            return;
        }

        var plan = Describe(values, source, relations);
        if (plan.Existing is not ExistingTables.Replace || await ConfirmAsync(shell, plan))
        {
            await CopyAsync(shell, plan);
        }
    }

    /// <summary>Asks before the rows of existing tables are removed.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="plan">Copy.</param>
    /// <returns>Whether to continue.</returns>
    private static async Task<bool> ConfirmAsync(AppShell shell, CopyPlan plan)
    {
        var inputs = shell.Inputs;
        var existing = await shell.Work.RunAsync(new($"Reading {plan.Target.Name}", plan.Target), (_, token) => Task.Run(() => CopyRun.FindExistingAsync(plan, token), token));
        if (!existing.Succeeded || existing.Result is not { Count: > 0 } names)
        {
            return existing.Succeeded;
        }

        var shown = names.Count > ShownNames ? $"{string.Join(", ", names.GetRange(0, ShownNames))} and {names.Count - ShownNames:N0} more" : string.Join(", ", names);
        return await shell.Dialogs.ConfirmAsync(
            $"Replace the rows of {StatusText.Count(names.Count, Table)}?",
            $"All rows of {shown} in {plan.Target.Name} are removed before the new rows are stored.",
            "Replace",
            true,
            isLate: shell.Interrupts(inputs));
    }

    /// <summary>Copies the tables while the user continues to work.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="plan">Copy.</param>
    /// <returns>Completion of the copy and its report.</returns>
    private static async Task CopyAsync(AppShell shell, CopyPlan plan)
    {
        var request = new WorkRequest($"Copying {StatusText.Count(plan.Items.Count, Table)} to {plan.Target.Name}", plan.Target)
        {
            Uses = plan.Source,
            Loss = plan.Existing switch
            {
                ExistingTables.Replace => "The new tables are removed again. Tables whose earlier rows were already removed stay empty.",
                ExistingTables.Add => "The new tables are removed again. Rows that were already added to other tables stay.",
                _ => "The new tables are removed again.",
            },
        };
        var inputs = shell.Inputs;
        var (succeeded, result) = await shell.Work.RunAsync(request, (progress, token) => Task.Run(() => CopyRun.RunAsync(plan, progress, token), token));
        await OpenTables.RefreshAsync(shell, plan.Target);
        await shell.RefreshAsync(plan.Target);
        if (!succeeded || result is null)
        {
            return;
        }

        var left = result.Rejected == 0 ? string.Empty : $", {StatusText.Rows(result.Rejected)} left out";
        var text = $"Copied {StatusText.Count(result.Tables, Table)} with {StatusText.Rows(result.Rows)} to {plan.Target.Name}{left}";
        shell.Work.Report(text);
        await CopyDialog.ReportAsync(shell, $"{text}.", [.. result.Notes, .. result.Problems], shell.Interrupts(inputs));
    }

    /// <summary>Reports whether a source has schemas.</summary>
    /// <param name="session">Source, or null.</param>
    /// <returns>Whether a schema can be chosen.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasSchemas(IDataSession? session) => session is not null && (session.Dialect.Features & DialectFeatures.Schemas) != 0;

    /// <summary>Creates the fields.</summary>
    /// <param name="sessions">Destinations.</param>
    /// <param name="source">Source of the tables.</param>
    /// <param name="parent">Entry with the tables, or null for all of them.</param>
    /// <param name="relations">Receives the tables by name.</param>
    /// <returns>Fields.</returns>
    private static FormField[] Fields(List<IDataSession> sessions, IDataSession source, CatalogItem? parent, Dictionary<string, CatalogItem> relations) =>
    [
        FormField.Choice(Target, "To", Array.ConvertAll([.. sessions], static session => new FormChoice($"{session.Name} ({session.Adapter})", session))),
        FormField.EditableChoice(Schema, "Schema") with
        {
            Placeholder = "Default",
            DependsOn = [Target],
            Load = static (values, token) => ImportForms.SchemasAsync(values.Choice<IDataSession>(Target)!, token),
            IsVisible = static values => HasSchemas(values.Choice<IDataSession>(Target)),
        },
        FormField.Columns(Tables, "Tables and views") with
        {
            Load = async (_, token) => await ExportDialog.RelationsAsync(source, parent, relations, token).ConfigureAwait(false),
            Validate = static values => values.Columns(Tables).Count == 0 ? "Select at least one table." : null,
            Help = "Views become tables with their current rows.",
        },
        FormField.Choice(
            Existing,
            "Tables that exist already",
            new("Stop and copy nothing", ExistingTables.Stop),
            new("Keep them as they are", ExistingTables.Skip),
            new("Add the rows", ExistingTables.Add),
            new("Replace all of their rows", ExistingTables.Replace)),
        FormField.Check(Keys, "Create keys, references and indexes", true),
        FormField.Check(Errors, "Leave out rows that do not fit") with { Help = "Otherwise the first such row stops the copy, and the new tables are removed again." },
    ];

    /// <summary>Describes the copy.</summary>
    /// <param name="values">Input.</param>
    /// <param name="source">Source of the tables.</param>
    /// <param name="relations">Tables by name.</param>
    /// <returns>Copy.</returns>
    private static CopyPlan Describe(FormValues values, IDataSession source, Dictionary<string, CatalogItem> relations)
    {
        var schema = values.Text(Schema);
        return new(
            source,
            Array.ConvertAll([.. values.Columns(Tables)], name => relations[name]),
            values.Choice<IDataSession>(Target)!,
            schema.Length == 0 ? null : schema,
            values.Choice<ExistingTables>(Existing),
            values.Flag(Keys),
            values.Flag(Errors));
    }
}
