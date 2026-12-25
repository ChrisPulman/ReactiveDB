// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Prepares the backup command of a server, which its own tool or the server itself runs.</summary>
internal static class BackupCommandForm
{
    /// <summary>Field of the database.</summary>
    private const string DatabaseField = "database";

    /// <summary>Field of the contents.</summary>
    private const string RowsField = "rows";

    /// <summary>Field of the format.</summary>
    private const string TextField = "text";

    /// <summary>Field of the finished command.</summary>
    private const string BackupField = "backup";

    /// <summary>Field of the command that restores the backup.</summary>
    private const string RestoreField = "restore";

    /// <summary>Field of the file.</summary>
    private const string FileField = "file";

    /// <summary>Editions of SQL Server that cannot compress backups.</summary>
    private static readonly string[] PlainEditions = ["Express", "Web"];

    /// <summary>Asks what to back up and shows the command.</summary>
    /// <param name="target">Server.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, (ProviderSession)target.Source);
        var isSqlServer = session.Provider == ProviderDialect.SqlServer;
        var (succeeded, server) = await shell.Work.RunAsync($"Reading {session.Name}", token => ServerQueries.For(session).Server.ReadAsync(session, token));
        if (!succeeded)
        {
            return;
        }

        var facts = server!.Row(0);
        var spec = new FormSpec($"Back up {session.Name}", "Show command", Fields(session, facts.Text(AdminNames.Database)))
        {
            Text = isSqlServer
                ? "The server writes the backup to its own disk. The statement opens in an editor, so that you can read it before it runs."
                : "A complete backup of a server needs the tool that belongs to it. This prepares the command, which you run in a terminal.",
        };
        if (await FormDialog.ShowAsync(shell, spec) is not { } values)
        {
            return;
        }

        var request = new BackupRequest(values.Text(DatabaseField), values.Text(FileField), isSqlServer || values.Flag(RowsField), values.Flag(TextField))
        {
            IsCompressed = Array.TrueForAll(PlainEditions, name => !facts.Text("Edition").StartsWith(name, StringComparison.Ordinal)),
        };
        if (!isSqlServer)
        {
            await ShowCommandAsync(shell, session, UserOf(session, facts.Text("Connected as")), request);
            return;
        }

        var (isRead, copy) = await shell.Work.RunAsync($"Reading the files of {request.Database}", token => BackupCommands.WriteCopyAsync(session, request, token));
        if (isRead)
        {
            shell.OpenEditor!(session, ScriptOf(session, request, copy!), $"Back up {request.Database}");
        }
    }

    /// <summary>Creates the questions.</summary>
    /// <param name="session">Server.</param>
    /// <param name="database">Open database.</param>
    /// <returns>The fields.</returns>
    private static List<FormField> Fields(ProviderSession session, string database)
    {
        var isSqlServer = session.Provider == ProviderDialect.SqlServer;
        var time = TimeProvider.System.GetLocalNow();
        List<FormField> fields =
        [
            FormField.EditableChoice(DatabaseField, "Database") with
            {
                IsRequired = true,
                Default = database,
                Load = async (_, token) => (await session.DatabasesAsync(token).ConfigureAwait(false)).ConvertAll(static name => new FormChoice(name)),
            },
        ];
        if (!isSqlServer)
        {
            fields.Add(FormField.Choice(RowsField, "Contents", new("Structure and rows", true), new("Structure only", false)));
        }

        if (session.Provider == ProviderDialect.PostgreSql)
        {
            fields.Add(FormField.Choice(
                TextField,
                "Format",
                new("Archive", false, "Compressed. Single tables can be restored from it."),
                new("SQL script", true, "Can be read and changed with a text editor.")));
        }

        fields.Add(FormField.Text(FileField, isSqlServer ? "File on the server" : "File") with
        {
            IsRequired = true,
            Suggest = values => $"{BackupFiles.Suggest(values.Text(DatabaseField), time)}{BackupCommands.ExtensionOf(session, values.Flag(TextField))}",
        });
        return fields;
    }

    /// <summary>Finds the name that the tools need. MySQL and MariaDB add the computer to it.</summary>
    /// <param name="session">Server.</param>
    /// <param name="account">Account as the server writes it.</param>
    /// <returns>The name.</returns>
    private static string UserOf(ProviderSession session, string account) =>
        session.Provider == ProviderDialect.MySql && account.LastIndexOf('@') is >= 0 and var at ? account[..at] : account;

    /// <summary>Writes the script that backs up a SQL Server database. Running all of it restores nothing.</summary>
    /// <param name="session">Server.</param>
    /// <param name="request">What to back up.</param>
    /// <param name="copy">Statement that restores the backup.</param>
    /// <returns>The script.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string ScriptOf(ProviderSession session, BackupRequest request, string copy) => string.Join(
        Environment.NewLine,
        BackupCommands.Write(session, string.Empty, request),
        string.Empty,
        "-- Check the finished backup",
        BackupCommands.WriteRestore(session, string.Empty, request),
        string.Empty,
        $"/* Restore it as another database. Write the name of that database in place of {BackupCommands.NewDatabase}, and run this without the signs around it",
        copy,
        "*/");

    /// <summary>Shows a prepared command.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Server.</param>
    /// <param name="user">Account.</param>
    /// <param name="request">What to back up.</param>
    /// <returns>Completion of the dialog.</returns>
    private static async Task ShowCommandAsync(AppShell shell, ProviderSession session, string user, BackupRequest request)
    {
        var command = BackupCommands.Write(session, user, request);
        var restore = BackupCommands.WriteRestore(session, user, request);

        // PowerShell is the usual terminal of Windows and refuses the sign with which the other shells read a file.
        var isWindows = OperatingSystem.IsWindows() && session.Provider == ProviderDialect.MySql;
        var note = isWindows ? " Run it in the Command Prompt, because PowerShell does not accept the sign <." : string.Empty;
        var help = $"Create an empty database first. Write its name in place of {BackupCommands.NewDatabase}.{note}";
        var spec = new FormSpec(
            $"Command to back up {request.Database}",
            "Copy the backup command",
            [
                FormField.MultiLine(BackupField, "Backup command", command) with { Help = "It asks for the password." },
                FormField.MultiLine(RestoreField, "Command to restore the backup", restore) with { Help = help },
            ]) { Text = "Run the command in a terminal.", IsWide = true };
        if (await FormDialog.ShowAsync(shell, spec) is { } values)
        {
            await ReportText.CopyAsync(shell, values.Text(BackupField), "The backup command was copied.");
        }
    }
}
