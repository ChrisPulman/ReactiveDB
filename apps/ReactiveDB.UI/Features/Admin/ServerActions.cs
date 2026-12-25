// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Actions on the lists of a database server.</summary>
internal static class ServerActions
{
    /// <summary>Gets the action that opens another database of the server.</summary>
    internal static AdminAction OpenDatabase { get; } = new("Open", "Open this database as a further source with the same account", OpenDatabaseAsync) { IsDefault = true };

    /// <summary>Gets the action that opens the maintenance form for the table in a row.</summary>
    internal static AdminAction Maintain { get; } = new("Maintain…", "Update statistics, rebuild or check this table", static target =>
        target.Shell.Commands.RunAsync(CommandNames.Maintain, new(target.Shell, target.Context.Session, TableActions.TableOf(target.Row))))
    {
        Applies = static row => row.Text(AdminNames.Table).Length != 0,
    };

    /// <summary>Gets the action that installs an extension of PostgreSQL.</summary>
    internal static AdminAction Install { get; } = new("Install…", "Add the functions and types of this extension to the database", InstallAsync) { Applies = static row => !row.Flag("Installed") };

    /// <summary>Gets the action that changes a setting stored in a SQLite file.</summary>
    internal static AdminAction ChangePragma { get; } = new("Change…", "Store another value in the file", ChangePragmaAsync)
    {
        IsDefault = true,
        Applies = static row => row.Flag(SqliteQueries.IsKept),
    };

    /// <summary>Creates the actions on sessions that a server supports.</summary>
    /// <param name="queries">Statements of the server.</param>
    /// <returns>The actions.</returns>
    internal static IReadOnlyList<AdminAction> OnSessions(ServerQueries queries)
    {
        var actions = new List<AdminAction>();
        if (queries.CancelSql is { } cancel)
        {
            const string warning = "The statement stops and its changes are undone. The session stays connected.";
            actions.Add(new("Cancel statement…", "Stop what this session is running. The session stays connected", target => StopAsync(
                target,
                AdminNames.Session,
                new("Cancel the statement of session {0}?", warning, "Cancel statement", "The statement of session {0} was canceled."),
                cancel)) { Applies = static row => row.Table.Position(AdminNames.Duration) < 0 || row[AdminNames.Duration] is not null });
        }

        if (queries.EndSql is not { } end)
        {
            return actions;
        }

        const string text = "The session is disconnected and its unfinished changes are undone. The program that uses it can report an error.";
        const string done = "Session {0} was ended.";
        actions.Add(new("End session…", "Disconnect this session", target => StopAsync(target, AdminNames.Session, new("End session {0}?", text, "End session", done), end)));
        actions.Add(new("End blocking session…", "Disconnect the session that this one waits for", target => StopAsync(
            target,
            AdminNames.BlockedBy,
            new("End session {0}, which blocks others?", text, "End session", done),
            end)) { Applies = static row => IdOf(row, AdminNames.BlockedBy) is not null });
        return actions;
    }

    /// <summary>Reads the first session number of a cell.</summary>
    /// <param name="row">Row.</param>
    /// <param name="title">Column.</param>
    /// <returns>The number, or null.</returns>
    private static long? IdOf(AdminRow row, string title) =>
        long.TryParse(row.Text(title).Split(',')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;

    /// <summary>Describes a session and asks before it is stopped.</summary>
    /// <param name="target">Row.</param>
    /// <param name="column">Column with the session.</param>
    /// <param name="question">Texts, in which {0} stands for the session.</param>
    /// <param name="write">Writes the statement.</param>
    /// <returns>Completion of the change.</returns>
    /// <exception cref="InputException">The row has no session.</exception>
    private static async Task StopAsync(AdminTarget target, string column, StopQuestion question, Func<long, string> write)
    {
        var row = target.Row;
        var id = IdOf(row, column) ?? throw new InputException("This row has no session.");
        var details = column == AdminNames.Session
            ? $"{row.Text(AdminNames.User)}{Environment.NewLine}{row.Text(AdminNames.Statement)}".Trim()
            : $"Session {row.Text(AdminNames.Session)} waits for it.";
        var number = id.ToString(CultureInfo.InvariantCulture);
        var text = $"{question.Text}{Environment.NewLine}{Environment.NewLine}{details}";
        if (!await target.Shell.Dialogs.ConfirmAsync(question.Title.Replace("{0}", number, StringComparison.Ordinal), text, question.Action, true))
        {
            return;
        }

        var session = (ProviderSession)target.Context.Session;
        var (succeeded, isStopped) = await target.Shell.Work.RunAsync($"{question.Action} {number}", token => AnswerAsync(session, write(id), token));
        if (succeeded)
        {
            target.Shell.Work.Report(isStopped ? question.Done.Replace("{0}", number, StringComparison.Ordinal) : $"Session {number} has already ended.");
        }

        target.Refresh();
    }

    /// <summary>Runs a statement that can answer whether it had an effect.</summary>
    /// <param name="session">Server.</param>
    /// <param name="sql">Statement.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>Whether it had an effect. A server that does not answer reports a failure instead.</returns>
    private static async Task<bool> AnswerAsync(ProviderSession session, string sql, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        var answer = true;
        if (result.Rows is not { } rows)
        {
            return answer;
        }

        await foreach (var row in rows.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            answer = AdminText.IsTrue(row[0]);
        }

        return answer;
    }

    /// <summary>Opens another database, or shows it when it is already open.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of opening.</returns>
    private static async Task OpenDatabaseAsync(AdminTarget target)
    {
        var session = (ProviderSession)target.Context.Session;
        var name = target.Row.Text(AdminNames.Name);
        var shell = target.Shell;
        if (shell.Sources.Find($"{ServerLocation.Of(session.Location)}/{name}") is { } open)
        {
            _ = shell.OpenSource(open);
            return;
        }

        _ = await shell.Sources.OpenAsync($"Opening {name}", async token => await session.OpenDatabaseAsync(name, token).ConfigureAwait(false), null);
    }

    /// <summary>Asks and installs an extension.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task InstallAsync(AdminTarget target)
    {
        var name = target.Row.Text(AdminNames.Name);
        var session = (ProviderSession)target.Context.Session;
        var sql = $"CREATE EXTENSION {session.Provider.Quote(name)}";
        var text = $"{target.Row.Text(AdminNames.Description)}{Environment.NewLine}{Environment.NewLine}It is added for every user of the database. This statement runs:{Environment.NewLine}{sql};";
        if (await target.Shell.Dialogs.ConfirmAsync($"Install {name}?", text, "Install")
            && await AdminWork.ExecuteAsync(target.Shell, session, $"Installing {name}", [sql], $"{name} was installed."))
        {
            target.Refresh();
        }
    }

    /// <summary>Asks for a new value of a setting in a SQLite file.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task ChangePragmaAsync(AdminTarget target)
    {
        const string field = "value";
        var name = target.Row.Text(AdminNames.Name);
        var session = (ProviderSession)target.Context.Session;
        string[] journals = ["delete", "wal", "truncate", "persist"];
        var input = name == "journal_mode"
            ? Shell.FormField.Choice(field, AdminNames.Value, Array.ConvertAll(journals, static mode => new Shell.FormChoice(mode, mode))) with { Default = target.Row.Text(AdminNames.Value) }
            : Shell.FormField.Number(field, AdminNames.Value, target.Row.Whole(AdminNames.Value)) with { IsWhole = true, IsRequired = true };
        var spec = new Shell.FormSpec($"Change {name}", "Change", [input])
        {
            Text = target.Row.Text(AdminNames.Description),
            Session = session,
            Reserves = session,
            Sql = values => $"PRAGMA {name} = {WantedOf(values, field)};{(IsLayout(name) ? $"{Environment.NewLine}VACUUM;" : string.Empty)}",
        };
        if (await Shell.FormDialog.ShowAsync(target.Shell, spec) is not { } values)
        {
            return;
        }

        var (wanted, sql) = (WantedOf(values, field), spec.Sql(values));
        var (succeeded, present) = await target.Shell.Work.RunAsync(new($"Changing {name}", session), (_, token) => ChangeAsync(session, sql, name, token));
        if (succeeded && present == wanted)
        {
            target.Shell.Work.Report($"{name} is {present} now.");
        }
        else if (succeeded)
        {
            target.Shell.Work.Report(new InvalidOperationException($"{name} is still {present}. SQLite does not accept {wanted} here, or another program uses the file."));
        }

        target.Refresh();
    }

    /// <summary>Reads the new value of a setting from its form.</summary>
    /// <param name="values">Form values.</param>
    /// <param name="field">Field of the value.</param>
    /// <returns>The value as SQLite writes it.</returns>
    private static string WantedOf(Shell.FormValues values, string field) => values.Number(field) is { } number ? number.ToString("0", CultureInfo.InvariantCulture) : values.Text(field);

    /// <summary>Reports whether a setting of a SQLite file describes its layout, which only changes when the file is written again.</summary>
    /// <param name="name">Setting.</param>
    /// <returns>Whether it does.</returns>
    private static bool IsLayout(string name) => name is "auto_vacuum" or "page_size";

    /// <summary>Changes a setting of a SQLite file and reads it again, because SQLite ignores what it cannot do.</summary>
    /// <param name="session">SQLite file.</param>
    /// <param name="sql">Statements.</param>
    /// <param name="name">Setting.</param>
    /// <param name="cancellationToken">Stops the statements.</param>
    /// <returns>The present value.</returns>
    private static async Task<string> ChangeAsync(ProviderSession session, string sql, string name, CancellationToken cancellationToken)
    {
        _ = await session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        var settings = await SqliteQueries.All.Settings.ReadAsync(session, cancellationToken).ConfigureAwait(false);
        return settings.Find(AdminNames.Name, name)?.Text(AdminNames.Value) ?? string.Empty;
    }
}
