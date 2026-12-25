// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Features.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features;

/// <summary>Looks after databases: backups, checks, the change log and statistics.</summary>
internal static class MaintenanceFeature
{
    /// <summary>Position of the commands that few users need.</summary>
    private const int Late = 5;

    /// <summary>Field of the file format.</summary>
    private const string FormatField = "format";

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        RegisterBackups(shell);
        RegisterTables(shell);
        shell.Commands.Register(
            new AppCommand(CommandNames.MergeLog, "Merge the change log into the file", CommandGroup.Maintain, MergeAsync)
            {
                Order = Late - 1,
                Tip = "A merged database opens faster and needs less space. Earlier versions can no longer be restored",
                NeedsSource = true,
                Accepts = IsWritableFile,
                Places = CommandPlaces.SourceMenu,
                Roles = StartRoles.Maintain,
            },
            new AppCommand(CommandNames.CopyReport, "Copy a report as Markdown", CommandGroup.Maintain, ReportText.RunAsync)
            {
                Order = Late,
                Tip = "Copy a description of this source with its size, health, tables and indexes",
                NeedsSource = true,
                Accepts = static session => session is NativeSession or ProviderSession or FileSession,
                Places = CommandPlaces.SourceMenu,
            },
            new AppCommand(CommandNames.ConvertFormat, "Convert the file format…", CommandGroup.Maintain, ConvertAsync)
            {
                Order = Late,
                Tip = "Rewrite the database file in another format",
                NeedsSource = true,
                Accepts = IsWritableFile,
            },
            new AppCommand(CommandNames.CheckFile, "Check a closed database for damage…", CommandGroup.Maintain, CheckFileAsync)
            {
                Order = 1,
                Tip = "Read every part of a database file or backup that is not open",
                Places = CommandPlaces.ToolsMenu,
                Roles = StartRoles.Maintain,
            });
    }

    /// <summary>Registers the commands that keep tables and views in order.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterTables(AppShell shell) => shell.Commands.Register(
        new AppCommand(CommandNames.UpdateStatistics, "Update statistics", CommandGroup.Maintain, AnalyzeAsync)
        {
            Order = 1 + 1,
            Tip = "Count the values of every table, so that query plans are based on the present data",
            NeedsSource = true,
            Accepts = static session => session is NativeSession || CanMaintain(session),
            Places = CommandPlaces.SourceMenu,
        },
        new AppCommand(CommandNames.Maintain, "Maintain…", CommandGroup.Maintain, MaintainForm.ShowAsync)
        {
            Order = 1 + 1,
            TitleFor = static target => target.Relation is { } table ? $"Maintain {table.Name}…" : "Maintain tables…",
            Tip = "Compact, check or rebuild tables and update statistics",
            NeedsSource = true,
            Accepts = CanMaintain,
            Applies = static target => target.Item is null or { Kind: CatalogKind.Table },
            Places = CommandPlaces.SourceMenu | CommandPlaces.RelationMenu,
            Roles = StartRoles.Maintain,
        },
        new AppCommand(CommandNames.RefreshView, "Refresh materialized view…", CommandGroup.Maintain, RefreshViewForm.ShowAsync)
        {
            Order = 1 + 1,
            Tip = "Run the query of the view again and store its present rows",
            NeedsSource = true,
            Accepts = CanMaintain,
            Applies = static target => StoredView.Is(target.Item),
            Places = CommandPlaces.RelationMenu,
        });

    /// <summary>Registers the commands that write and read copies.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterBackups(AppShell shell) => shell.Commands.Register(
        new AppCommand(CommandNames.SaveMemory, "Save the in-memory database to a file…", CommandGroup.Maintain, SaveMemoryAsync)
        {
            Tip = "Keep the tables of a database that exists only in memory",
            NeedsSource = true,
            Accepts = static session => session is NativeSession { File: null },
            Places = CommandPlaces.SourceMenu,
        },
        new AppCommand(CommandNames.BackUp, "Back up…", CommandGroup.Maintain, BackUpAsync)
        {
            IsMain = true,
            Order = 1,
            TitleFor = static target => target.Session is { } session && CanBackUp(session) ? $"Back up {session.Name}…" : "Back up…",
            Tip = "Write a consistent copy while the database stays in use",
            NeedsSource = true,
            Accepts = CanBackUp,
            Places = CommandPlaces.SourceMenu,
            Roles = StartRoles.Maintain,
        },
        new AppCommand(CommandNames.Restore, "Restore a backup…", CommandGroup.Maintain, static target => Backups.RestoreAsync(target.Shell, string.Empty))
        {
            Order = 1,
            Tip = "Write a ReactiveDB backup to a new database file and open it",
            Places = CommandPlaces.ToolsMenu,
            Roles = StartRoles.Maintain,
        },
        new AppCommand(CommandNames.Check, "Check for damage…", CommandGroup.Maintain, CheckAsync)
        {
            Order = 1 + 1,
            Tip = "Read every part of this database and report what was found",
            NeedsSource = true,
            Accepts = CanBackUp,
            Places = CommandPlaces.SourceMenu,
        },
        new AppCommand(CommandNames.BackupCommand, "Prepare a backup command…", CommandGroup.Maintain, BackupCommandForm.ShowAsync)
        {
            Order = 1,
            Tip = "Write the command line for the backup tool of this server",
            NeedsSource = true,
            Accepts = static session => session is ProviderSession provider && provider.Provider != ProviderDialect.Sqlite,
            Places = CommandPlaces.SourceMenu,
        });

    /// <summary>Reports whether the tables of a source can be maintained with statements.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether they can.</returns>
    private static bool CanMaintain(IDataSession session) => session is ProviderSession { IsReadOnly: false };

    /// <summary>Reports whether a source is a database file that can be changed.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether its file can be rewritten.</returns>
    private static bool IsWritableFile(IDataSession session) => session is NativeSession { File: not null, IsReadOnly: false };

    /// <summary>Reports whether a source can be backed up by this application.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it can.</returns>
    private static bool CanBackUp(IDataSession session) => session is NativeSession { File: not null } || (session is ProviderSession provider && provider.Provider == ProviderDialect.Sqlite);

    /// <summary>Folds the change log into the database file. It asks first when earlier versions are lost.</summary>
    /// <param name="target">Database.</param>
    /// <returns>Completion of the merge.</returns>
    private static async Task MergeAsync(CommandTarget target)
    {
        var session = (NativeSession)target.Source;
        var commits = await Task.Run(() => DatabaseFiles.Measure(session.Store.Path!).Segments);
        const string lost = "After the merge, earlier versions can no longer be opened or restored.";
        var text = $"The change log holds {StatusText.Count(commits, "commit")}. {lost} The present tables and rows stay as they are.";
        if (commits != 0 && !await target.Shell.Dialogs.ConfirmAsync($"Merge the change log of {session.Name}?", text, "Merge", true))
        {
            return;
        }

        _ = await AdminWork.RunAsync(
            target.Shell,
            new($"Merging the change log of {session.Name}", session),
            $"The change log of {session.Name} was merged.",
            (progress, token) => NativeMaintenance.CheckpointAsync(session.Store, progress, token));
    }

    /// <summary>Writes a consistent copy of a database.</summary>
    /// <param name="target">Database.</param>
    /// <returns>Completion of the backup.</returns>
    private static Task<bool> BackUpAsync(CommandTarget target) => target.Source is ProviderSession provider
        ? SqliteBackups.WriteAsync(target.Shell, provider)
        : Backups.WriteAsync(target.Shell, (NativeSession)target.Source);

    /// <summary>Writes a database in memory to a file and opens it.</summary>
    /// <param name="target">Database.</param>
    /// <returns>Completion of the work.</returns>
    private static async Task SaveMemoryAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, (NativeSession)target.Source);
        var spec = Backups.NewFile($"Save {session.Name} to a file", "Save", BackupFiles.SuggestNew(session.Name)) with
        {
            Reserves = session,
            Text = "All tables are written to a new database file. The database in memory stays open until you close it. Later changes to it are not written to the file.",
        };
        if (await FormDialog.ShowAsync(shell, spec) is not { } values)
        {
            return;
        }

        var path = Backups.PathOf(values);
        if (await AdminWork.RunAsync(shell, new($"Saving {session.Name}", session), $"Saved to {path}", (progress, token) => NativeMaintenance.BackUpAsync(session.Store, path, progress, token)))
        {
            await Backups.OpenAsync(shell, values, path);
        }
    }

    /// <summary>Checks an open database.</summary>
    /// <param name="target">Database.</param>
    /// <returns>Completion of the report.</returns>
    private static async Task CheckAsync(CommandTarget target)
    {
        if (target.Source is ProviderSession provider)
        {
            await SqliteBackups.ShowCheckAsync(target.Shell, new($"Checking {provider.Name}", provider), (progress, token) => SqliteReports.CheckAsync(provider, progress, token));
        }
        else if (target.Source is NativeSession session && await MemoryQuestion.AcceptsAsync(target.Shell, session.Store.Path))
        {
            await Backups.CheckAsync(target.Shell, new($"Checking {session.Name}", session), (progress, token) => NativeMaintenance.VerifyAsync(session.Store, progress, token));
        }
    }

    /// <summary>Checks a database or backup that is not open.</summary>
    /// <param name="target">Application.</param>
    /// <returns>Completion of the report.</returns>
    private static async Task CheckFileAsync(CommandTarget target)
    {
        var types = new (string Name, string[] Extensions)[]
        {
            ("ReactiveDB databases and backups", [SourceFactory.DatabaseExtension, NativeMaintenance.GzipExtension, NativeMaintenance.ZstandardExtension]),
        };
        if (await target.Shell.Files.OpenAsync("Check a ReactiveDB database", types) is { } path && await MemoryQuestion.AcceptsAsync(target.Shell, path))
        {
            await Backups.CheckAsync(target.Shell, new($"Checking {Path.GetFileName(path)}"), (progress, token) => Backups.VerifyAsync(path, progress, token));
        }
    }

    /// <summary>Updates the statistics of every table.</summary>
    /// <param name="target">Source.</param>
    /// <returns>Completion of the update.</returns>
    private static Task<bool> AnalyzeAsync(CommandTarget target) => target.Source is ProviderSession
        ? MaintainForm.UpdateStatisticsAsync(target)
        : AdminWork.ExecuteAsync(target.Shell, target.Source, $"Updating the statistics of {target.Source.Name}", ["ANALYZE"], $"The statistics of {target.Source.Name} are up to date.");

    /// <summary>Asks for a file format and rewrites the database.</summary>
    /// <param name="target">Database.</param>
    /// <returns>Completion of the conversion.</returns>
    private static async Task ConvertAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, (NativeSession)target.Source);
        var present = await Task.Run(() => NativeMaintenance.FormatAsync(session.Store, CancellationToken.None));
        FormChoice[] formats =
        [
            new(NativeHealth.FormatName(CheckpointFormat.Compact), CheckpointFormat.Compact, "The smallest file, rewritten completely. Every version of ReactiveDB reads it."),
            new(NativeHealth.FormatName(CheckpointFormat.Paged), CheckpointFormat.Paged, "Adds a checksum to every page, so that damage is found page by page."),
            new(
                NativeHealth.FormatName(CheckpointFormat.Incremental),
                CheckpointFormat.Incremental,
                "Merging writes only changed pages, which suits large databases. Older versions of ReactiveDB cannot read it."),
        ];
        var spec = new FormSpec(
            $"Convert the file format of {session.Name}",
            "Convert",
            [FormField.Choice(FormatField, "Format", formats) with { Default = present }])
        {
            Reserves = session,
            Text = $"The present format is {NativeHealth.FormatName(present)}. Converting also merges the change log, so earlier versions can no longer be restored.",
            Validate = values => values.Choice<CheckpointFormat>(FormatField) == present ? "The database already has this format." : null,
        };
        if (await FormDialog.ShowAsync(shell, spec) is not { } values)
        {
            return;
        }

        var format = values.Choice<CheckpointFormat>(FormatField);
        _ = await AdminWork.RunAsync(
            shell,
            new($"Converting {session.Name}", session),
            $"{session.Name} now has the format {NativeHealth.FormatName(format)}.",
            (progress, token) => NativeMaintenance.ConvertAsync(session.Store, format, progress, token));
    }
}
