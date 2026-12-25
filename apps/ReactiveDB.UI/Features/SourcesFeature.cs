// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Sources;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features;

/// <summary>Creates, opens, refreshes and closes data sources.</summary>
internal sealed class SourcesFeature
{
    /// <summary>Position of commands after the usual ones of their group.</summary>
    private const int LaterOrder = 10;

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Latest creation of the sample database.</summary>
    private Task _sample = Task.CompletedTask;

    /// <summary>Number of in-memory databases created.</summary>
    private int _memories;

    /// <summary>Initializes a new instance of the <see cref="SourcesFeature"/> class.</summary>
    /// <param name="shell">Application.</param>
    private SourcesFeature(AppShell shell) => _shell = shell;

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var feature = new SourcesFeature(shell);
        var memory = new SourceMemory(shell.Settings.Folder) { Saving = shell.Settings.Include };
        var opener = new DatabaseOpener(shell, memory);
        var servers = new ServerCommands(shell, memory, PasswordVault.Find());
        var databases = new DatabaseCommands(shell, opener, memory);
        shell.Sources.Openers.Add(opener.TryOpenAsync);
        shell.Sources.Reconnect = recent => recent.IsServer ? servers.ConnectAsync(recent) : databases.OpenReadOnlyAsync(recent.Location);
        shell.Commands.AddEntries(CommandPlaces.OpenMenu, feature.Recent);
        feature.RegisterNew();
        feature.RegisterOpen();
        databases.Register();
        servers.Register();
        var combined = new CombineCommands(shell);
        combined.Register();
        new AttachmentCommands(shell, opener, memory, combined).Register();
        new FolderCommands(shell, memory).Register();
        shell.Commands.Register(
            new AppCommand(CommandIds.Refresh, "Refresh", CommandGroup.Sources, static target => target.Shell.RefreshAsync(target.Source))
            {
                IsMain = true,
                Order = LaterOrder,
                Tip = "Read the tables of the source again",
                Gesture = new(Key.F5),
                NeedsSource = true,
                Places = CommandPlaces.SourceMenu,
            },
            new AppCommand("close-source", "Close source", CommandGroup.Close, static target => target.Shell.Sources.CloseAsync(target.Source))
            {
                TitleFor = static target => target.Session is { } session ? $"Close {session.Name}" : "Close source",
                Tip = "Close the source and its pages",
                NeedsSource = true,
                Places = CommandPlaces.SourceMenu,
            });
    }

    /// <summary>Registers the commands that create databases.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void RegisterNew() => _shell.Commands.Register(
        new AppCommand(CommandIds.NewDatabase, "New ReactiveDB database…", CommandGroup.New, static target => DatabaseForms.CreateDatabaseAsync(target.Shell))
        {
            Order = LaterOrder,
            Tip = "Create an empty database file",
            Places = CommandPlaces.NewMenu,
            Roles = StartRoles.Design,
        },
        new AppCommand("new-memory", "New in-memory database", CommandGroup.New, _ => CreateMemoryAsync())
        {
            Order = LaterOrder,
            Tip = "Create a database for experiments, which is discarded when it closes",
            Places = CommandPlaces.NewMenu,
        },
        new AppCommand("new-sqlite", "New SQLite database…", CommandGroup.New, static target => DatabaseForms.CreateSqliteAsync(target.Shell))
        {
            Order = LaterOrder,
            Tip = "Create an empty SQLite file",
            Places = CommandPlaces.NewMenu,
        },
        new AppCommand(CommandIds.Sample, "Sample data", CommandGroup.New, _ => CreateSampleAsync())
        {
            Order = LaterOrder,
            Tip = "Create a small shop database in memory to explore",
            Places = CommandPlaces.NewMenu,
            Roles = StartRoles.Look,
        });

    /// <summary>Registers the commands that open sources.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void RegisterOpen() => _shell.Commands.Register(
        new AppCommand(CommandIds.OpenFile, "Open database or data file…", CommandGroup.Sources, _ => OpenFileAsync())
        {
            Tip = "Open a ReactiveDB or SQLite database, or a CSV, JSON, Parquet or Excel file",
            Gesture = new(Key.O, KeyModifiers.Control),
            Places = CommandPlaces.OpenMenu,
            Roles = StartRoles.Look,
        },
        new AppCommand("open-folder", "Open folder, Delta Lake or Iceberg table…", CommandGroup.Sources, _ => OpenFolderAsync())
        {
            Order = 1,
            Tip = "Every data file in the folder becomes a table",
            Places = CommandPlaces.OpenMenu,
        },
        new AppCommand("clear-recent", "Clear the list of recent sources", CommandGroup.Sources, static target => target.Shell.Settings.Update(static current => current with { Recent = [] }))
        {
            Order = LaterOrder,
            Tip = "Forget which databases, files and servers were opened",
            Applies = static target => target.Shell.Settings.State.Value.Recent.Count != 0,
        });

    /// <summary>Lists the recent sources for the Open menu and the palette.</summary>
    /// <returns>The choices.</returns>
    private List<PaletteEntry> Recent()
    {
        var entries = new List<PaletteEntry>();
        foreach (var recent in _shell.Settings.State.Value.Recent)
        {
            // A menu shows only the title, which is often the same for several servers.
            var (title, detail, icon) = recent.IsServer
                ? ($"{recent.Name}, {recent.Place}", "Recent", Icons.Server)
                : (recent.Name, $"Recent, {recent.Place}", Icons.Recent);
            entries.Add(new(title, detail, icon, () => _shell.Sources.OpenRecentAsync(recent)));
        }

        return entries;
    }

    /// <summary>Creates an in-memory database.</summary>
    /// <returns>Completion of the first catalog read.</returns>
    private Task CreateMemoryAsync()
    {
        _memories++;
        return _shell.Sources.AddAsync(SourceFactory.CreateMemory(_memories), null);
    }

    /// <summary>Creates the sample database. Pressing the button again while it is created does not create a second one.</summary>
    /// <returns>The source, or null when it could not be created.</returns>
    private Task CreateSampleAsync()
    {
        if (!_sample.IsCompleted)
        {
            return _sample;
        }

        _memories++;
        var number = _memories;
        _sample = _shell.Sources.OpenAsync("Creating sample data", token => SampleShop.CreateAsync(number, token), null);
        return _sample;
    }

    /// <summary>Chooses and opens a file.</summary>
    /// <returns>Completion of opening.</returns>
    private async Task OpenFileAsync()
    {
        if (await _shell.Files.OpenAsync("Open a database or data file", true) is { } path)
        {
            _ = await _shell.Sources.OpenPathAsync(path);
        }
    }

    /// <summary>Chooses and opens a folder.</summary>
    /// <returns>Completion of opening.</returns>
    private async Task OpenFolderAsync()
    {
        if (await _shell.Files.OpenFolderAsync("Open a folder of data files") is { } path)
        {
            _ = await _shell.Sources.OpenPathAsync(path);
        }
    }
}
