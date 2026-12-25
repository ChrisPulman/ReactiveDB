// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Opens and copies database files, and protects them from changes.</summary>
/// <param name="shell">Application.</param>
/// <param name="opener">Opens ReactiveDB files.</param>
/// <param name="memory">Remembered facts about files.</param>
internal sealed class DatabaseCommands(AppShell shell, DatabaseOpener opener, SourceMemory memory)
{
    /// <summary>Position after the commands that open sources.</summary>
    private const int OpenOrder = 1;

    /// <summary>Position after the commands that change the source.</summary>
    private const int LaterOrder = 12;

    /// <summary>Position of commands that are seldom needed.</summary>
    private const int LastOrder = 14;

    /// <summary>Registers the commands.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Register() => shell.Commands.Register(
        new AppCommand("open-read-only", "Open database read-only…", CommandGroup.Sources, _ => OpenReadOnlyAsync())
        {
            Order = OpenOrder,
            Tip = "Open a ReactiveDB or SQLite database in which nothing can be changed",
            Places = CommandPlaces.OpenMenu,
        },
        new AppCommand("protect-source", "Refuse or allow changes", CommandGroup.Sources, target => ProtectAsync((NativeSession)target.Source))
        {
            Order = LaterOrder,
            TitleFor = static target => target.Session is NativeSession { IsReadOnly: true } ? "Allow changes" : "Refuse changes",
            Tip = "Protect the database from changes by this application, or end the protection",
            NeedsSource = true,
            Accepts = static session => session is NativeSession { IsCopy: false },
            Places = CommandPlaces.SourceMenu,
        },
        new AppCommand(CommandIds.SaveCopy, "Save a copy as…", CommandGroup.Sources, target => DatabaseForms.SaveCopyAsync(shell, (NativeSession)target.Source))
        {
            Order = LaterOrder + 1,
            Tip = "Write everything that is stored now to a new database file",
            NeedsSource = true,
            Accepts = static session => session is NativeSession,
            Places = CommandPlaces.SourceMenu,
        },
        new AppCommand("table-fields", "Choose the identifying fields again…", CommandGroup.Sources, target => AskAgainAsync((NativeSession)target.Source))
        {
            Order = LastOrder,
            Tip = "Change which field identifies a row of the tables that a .NET application created",
            NeedsSource = true,
            Accepts = static session => session is NativeSession { IsCopy: false, Store.ApplicationTables.Count: not 0 },
            Places = CommandPlaces.SourceMenu,
        },
        new AppCommand("application-table", "What is an application table?", CommandGroup.Names, ExplainAsync)
        {
            Order = LaterOrder,
            Tip = "Explain why the rows of this table cannot be changed here",
            Applies = static target => IdentityOf(target) is not null,
            Places = CommandPlaces.RelationMenu,
        });

    /// <summary>Opens a file without allowing changes, or selects it when it is already open.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Completion after the database is shown.</returns>
    internal async Task OpenReadOnlyAsync(string path)
    {
        if (shell.Sources.Find(path) is { } open)
        {
            shell.Explorer.Select(open, null);
            shell.Work.Report($"{open.Name} is already open. Use 'Refuse changes' in its menu to protect it.");
            return;
        }

        if (DatabaseOpener.IsDatabase(path))
        {
            _ = await opener.OpenAsync(path, true);
        }
        else if (await Task.Run(() => SourceFactory.IsSqlite(path)))
        {
            var recent = new State.RecentSource(string.Empty, path, Extra: State.RecentSource.ReadOnly);
            _ = await shell.Sources.OpenAsync($"Opening {Path.GetFileName(path)}", token => SourceFactory.OpenSqliteAsync(path, false, true, token), recent);
        }
        else
        {
            // Data files are never changed.
            _ = await shell.Sources.OpenPathAsync(path);
        }
    }

    /// <summary>Finds the field that identifies the rows of a table of a .NET application.</summary>
    /// <param name="target">Table.</param>
    /// <returns>The table with its field, or null for an ordinary table.</returns>
    private static ApplicationTable? IdentityOf(CommandTarget target)
    {
        if (target is not { Session: NativeSession session, Relation: { Database: null } relation })
        {
            return null;
        }

        foreach (var table in session.Store.ApplicationTables)
        {
            if (table.Name.Equals(relation.Name, StringComparison.OrdinalIgnoreCase))
            {
                return table;
            }
        }

        return null;
    }

    /// <summary>Explains a table of a .NET application.</summary>
    /// <param name="target">Table.</param>
    /// <returns>Completion after the message was closed.</returns>
    private static Task ExplainAsync(CommandTarget target)
    {
        var table = IdentityOf(target)!;
        var identity = table.Key is { } key
            ? $"The field {key} identifies a row."
            : "No field identifies a row, so every distinct row is kept.";
        return target.Shell.Dialogs.MessageAsync(
            $"{table.Name} is an application table",
            $"A .NET application created {table.Name} and stores complete objects in it. You can read, search, export and copy its rows here. "
            + "Only the application knows how to store them, so rows and columns cannot be changed here. To change rows, copy the table to a new one first."
            + $"{Environment.NewLine}{Environment.NewLine}{identity} If this is wrong, use 'Choose the identifying fields again…' in the menu of {target.Source.Name}.");
    }

    /// <summary>Chooses a file and opens it without allowing changes.</summary>
    /// <returns>Completion after the database is shown.</returns>
    private async Task OpenReadOnlyAsync()
    {
        if (await shell.Files.OpenAsync("Open a database read-only", [("Databases", [SourceFactory.DatabaseExtension, .. SourceFactory.SqliteExtensions])]) is { } path)
        {
            await OpenReadOnlyAsync(Path.GetFullPath(path));
        }
    }

    /// <summary>Starts or stops refusing changes.</summary>
    /// <param name="session">Database.</param>
    /// <returns>Completion after the explorer shows the new state.</returns>
    private async Task ProtectAsync(NativeSession session)
    {
        session.Store.SetReadOnly(!session.IsReadOnly);
        await shell.RefreshAsync(session);
        shell.Work.Report(session.IsReadOnly
            ? $"{session.Name} refuses every change from now on."
            : $"{session.Name} can be changed. Open its tables again to edit their rows.");
    }

    /// <summary>Opens a database again and asks about its tables.</summary>
    /// <param name="session">Database.</param>
    /// <returns>Completion after the database is shown again.</returns>
    private async Task AskAgainAsync(NativeSession session)
    {
        var (path, isReadOnly) = (session.Location, session.IsReadOnly);
        if (!await shell.Sources.CloseAsync(session) || await opener.OpenAsync(path, isReadOnly, true) is not null)
        {
            return;
        }

        // Without new answers, the earlier ones still apply.
        if (memory.Find(path).Keys is not null && shell.Work.Latest.Value is { IsError: false })
        {
            _ = await opener.OpenAsync(path, isReadOnly);
        }
    }
}
