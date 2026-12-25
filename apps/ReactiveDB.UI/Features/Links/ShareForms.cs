// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Links;

namespace ReactiveDB.UI.Features.Links;

/// <summary>Asks where and how a database is shared.</summary>
internal static class ShareForms
{
    /// <summary>Tables field.</summary>
    private const string TablesField = "tables";

    /// <summary>Field that chooses who can connect.</summary>
    private const string AccessField = "access";

    /// <summary>Port field.</summary>
    private const string PortField = "port";

    /// <summary>Field that starts sharing with the database.</summary>
    private const string StartField = "start";

    /// <summary>Smallest port that needs no special rights.</summary>
    private const int FirstPort = 1024;

    /// <summary>Asks for the first settings and starts to share a database.</summary>
    /// <param name="scope">Database.</param>
    /// <returns>Whether the database is shared now.</returns>
    internal static async Task<bool> SetUpAsync(ShareScope scope)
    {
        var (succeeded, found) = await scope.Shell.Work.RunAsync($"Reading the tables of {scope.Name}", async token =>
            (Tables: await ShareTables.ReadAsync(scope.Database.Session, token).ConfigureAwait(false), Port: LinkAddresses.FreePort()));
        if (!succeeded)
        {
            return false;
        }

        var choices = new List<FormChoice>(found.Tables.Count);
        foreach (var (name, item) in found.Tables)
        {
            choices.Add(new(name, Detail: item.Kind is CatalogKind.View ? "view" : "table"));
        }

        List<FormField> fields = [];
        if (choices.Count > 0)
        {
            fields.Add(FormField.Columns(TablesField, "Tables that others can read", [.. choices]) with
            {
                Help = "Each selected table gets a query, such as orders.list. Add other queries and commands later.",
            });
        }

        fields.AddRange(Settings(scope, scope.Definition with { Port = found.Port }));
        var form = new FormSpec($"Share {scope.Name}", "Share", fields)
        {
            Text = "Others use the database through queries and commands that you choose. ReactiveDB creates the certificates that protect the connection.",
            Submit = (values, progress, token) =>
            {
                progress.Report(new("Creating certificates"));
                return StartAsync(scope, values, found.Tables, token);
            },
        };
        if (await FormDialog.ShowAsync(scope.Shell, form) is null)
        {
            return false;
        }

        scope.Shell.Work.Report($"{scope.Name} is shared. Invite someone to use it.");
        return true;
    }

    /// <summary>Changes the settings. A running server starts again when its address changes.</summary>
    /// <param name="scope">Database.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ChangeAsync(ShareScope scope)
    {
        var form = new FormSpec($"Settings for sharing {scope.Name}", "Save", Settings(scope, scope.Definition))
        {
            Submit = (values, _, _) =>
            {
                var previous = scope.Definition;
                var changed = Read(values, previous);
                var moves = scope.Database.IsRunning && (previous.Port != changed.Port || previous.OnlyThisComputer != changed.OnlyThisComputer);
                return moves ? scope.Database.MoveAsync(current => Read(values, current)) : scope.Database.UpdateAsync(current => Read(values, current));
            },
        };
        if (await FormDialog.ShowAsync(scope.Shell, form) is not null)
        {
            scope.Shell.Work.Report($"The settings for sharing {scope.Name} were saved.");
        }
    }

    /// <summary>Stops sharing after asking when clients are connected.</summary>
    /// <param name="scope">Database.</param>
    /// <returns>Whether nobody can connect any more.</returns>
    internal static async Task<bool> StopAsync(ShareScope scope)
    {
        var connected = scope.Database.Connected;
        if (connected.Count > 0 && !await scope.Shell.Dialogs.ConfirmAsync($"Stop sharing {scope.Name}?", Consequence(connected), "Stop sharing", true))
        {
            return false;
        }

        return await scope.RunAsync($"Closing the connections to {scope.Name}", $"{scope.Name} is not shared any more.", scope.Database.StopAsync);
    }

    /// <summary>Forgets the operations, clients and settings of a database after asking.</summary>
    /// <param name="scope">Database.</param>
    /// <returns>Completion of the change.</returns>
    internal static async Task ForgetAsync(ShareScope scope)
    {
        var definition = scope.Definition;
        var counts = $"{StatusText.Count(definition.Operations.Count, "operation")} and {StatusText.Count(definition.Clients.Count, "client")}";
        var text = $"Sharing stops, and {counts} are deleted from the settings of this computer. The clients lose their access for good. The database does not change.";
        if (await scope.Shell.Dialogs.ConfirmAsync($"Forget how {scope.Name} is shared?", text, "Forget", true))
        {
            _ = await scope.RunAsync($"Forgetting how {scope.Name} is shared", $"{scope.Name} is not shared any more, and its operations and clients were deleted.", scope.Database.ForgetAsync);
        }
    }

    /// <summary>Explains what happens to connected clients.</summary>
    /// <param name="connected">Connected clients.</param>
    /// <returns>Plain text.</returns>
    internal static string Consequence(IReadOnlyList<SharedClient> connected) => connected.Count == 0
        ? "No client is connected now, but invited clients cannot connect until you share it again."
        : $"{ShareFacts.Describe(connected)}. Their connections close, and running operations are stopped.";

    /// <summary>Saves the first settings and starts the server.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="values">Submitted values.</param>
    /// <param name="tables">Tables by displayed name.</param>
    /// <param name="cancellationToken">Stops the preparation.</param>
    /// <returns>Completion after clients can connect.</returns>
    private static async Task StartAsync(ShareScope scope, FormValues values, OrderedDictionary<string, CatalogItem> tables, CancellationToken cancellationToken)
    {
        var session = scope.Database.Session;
        var definition = Read(values, scope.Definition);
        foreach (var name in values.Columns(TablesField))
        {
            var sql = session.SelectSql(tables[name]).TrimEnd().TrimEnd(';');
            var columns = await LinkCheck.ColumnsAsync(session, sql, cancellationToken).ConfigureAwait(false);
            definition = definition.With(null, new(LinkCheck.Suggest(tables[name].Name, definition.Operations), sql, false, $"Rows of {name}") { Columns = columns });
        }

        var previous = scope.Definition;
        await scope.Database.UpdateAsync(_ => definition).ConfigureAwait(false);
        try
        {
            await scope.Database.StartAsync().ConfigureAwait(false);
        }
        catch
        {
            // The form stays open for another attempt, which adds the operations again.
            await scope.Database.UpdateAsync(_ => previous).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Describes the settings.</summary>
    /// <param name="scope">Database.</param>
    /// <param name="definition">First values.</param>
    /// <returns>The fields.</returns>
    private static List<FormField> Settings(ShareScope scope, SharedDefinition definition)
    {
        List<FormField> fields =
        [
            FormField.Choice(AccessField, "Who can connect", new("Programs on this computer", true), new("Computers in your network", false)) with { Default = definition.OnlyThisComputer },
            FormField.Number(PortField, "Port", definition.Port) with
            {
                IsRequired = true,
                IsWhole = true,
                Minimum = FirstPort,
                Maximum = ushort.MaxValue,
                Help = "Clients need the same port. Change it only when another program uses it.",
            },
            FormField.Note(LinkFirewall.Hint(definition.Port)) with { IsVisible = static values => values[AccessField] is false },
        ];
        fields.Add(scope.Database.IsStored
            ? FormField.Check(StartField, "Share it again whenever it is opened on this computer", definition.StartsWithDatabase)
            : FormField.Note("This database exists only in memory. What you share is forgotten when it closes."));
        return fields;
    }

    /// <summary>Reads the settings.</summary>
    /// <param name="values">Submitted values.</param>
    /// <param name="definition">Definition with the other values.</param>
    /// <returns>The changed definition.</returns>
    private static SharedDefinition Read(FormValues values, SharedDefinition definition) => definition with
    {
        OnlyThisComputer = values[AccessField] is true,
        Port = (int)values.Whole(PortField),
        StartsWithDatabase = values.Flag(StartField),
    };
}
