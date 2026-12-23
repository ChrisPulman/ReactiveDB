// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Connects user actions to data sources. Slow work always runs through the tracker or a dialog.</summary>
/// <param name="settings">Preferences.</param>
/// <param name="work">Operation tracker.</param>
/// <param name="explorer">Open sources.</param>
/// <param name="tabs">Open editors.</param>
/// <param name="dialogs">Dialog host.</param>
internal sealed class SourceActions(SettingsStore settings, WorkTracker work, ExplorerView explorer, QueryTabs tabs, DialogHost dialogs)
{
    /// <summary>Rows selected when a relation is opened.</summary>
    private const int RelationRows = 1000;

    /// <summary>Height of the value viewer.</summary>
    private const double InspectorHeight = 260;

    /// <summary>File dialogs.</summary>
    private readonly Files _files = new(tabs);

    /// <summary>Open sources.</summary>
    private readonly List<IDataSession> _sessions = [];

    /// <summary>Number of in-memory databases created.</summary>
    private int _memories;

    /// <summary>Gets the open sources.</summary>
    internal IReadOnlyList<IDataSession> Sessions => _sessions;

    /// <summary>Gets the operation tracker.</summary>
    internal WorkTracker Work => work;

    /// <summary>Gets the source of the active editor or explorer entry.</summary>
    private IDataSession? Selected => explorer.Selected?.Session ?? tabs.Current?.Session;

    /// <summary>Lists the actions that create databases.</summary>
    /// <returns>Menu contents.</returns>
    internal IReadOnlyList<Control> NewCommands() =>
    [
        Build.Command("ReactiveDB database…", () => _ = CreateAsync("ReactiveDB database", SourceFactory.DatabaseExtension, SourceFactory.OpenDatabaseAsync)),
        Build.Command("In-memory database", CreateMemory),
        Build.Command("SQLite database…", () => _ = CreateAsync("SQLite database", ".db", SourceFactory.OpenSqliteAsync)),
    ];

    /// <summary>Lists the actions that open sources, including recent ones.</summary>
    /// <returns>Menu contents.</returns>
    internal IReadOnlyList<Control> OpenCommands()
    {
        var commands = new List<Control>
        {
            Build.Command("Database or data file…", () => _ = OpenFileAsync()),
            Build.Command("Folder of data files, Delta Lake or Iceberg table…", () => _ = OpenFolderAsync()),
        };
        if (settings.State.Value.Recent.Count == 0)
        {
            return commands;
        }

        commands.Add(new Separator());
        foreach (var recent in settings.State.Value.Recent)
        {
            var command = Build.Command(recent.Name, () => OpenRecent(recent));
            ToolTip.SetTip(command, recent.Location);
            commands.Add(command);
        }

        return commands;
    }

    /// <summary>Lists maintenance actions for the selected source.</summary>
    /// <returns>Menu contents.</returns>
    internal IReadOnlyList<Control> SelectedCommands()
    {
        var verify = Build.Command("Check the integrity of a closed database…", () => _ = VerifyAsync());
        return Selected is { } session ? [.. SessionCommands(session), new Separator(), verify] : [verify];
    }

    /// <summary>Lists the actions for an explorer entry.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>Menu contents.</returns>
    internal IReadOnlyList<Control> Commands(ExplorerNode node) => node.Item is { IsRelation: true }
        ? [Build.Command("Query rows", () => QueryRelation(node)), new Separator(), .. SessionCommands(node.Session)]
        : SessionCommands(node.Session);

    /// <summary>Handles a shortcut.</summary>
    /// <param name="key">Pressed key.</param>
    /// <param name="command">Whether Control or Command is held.</param>
    /// <returns>Whether the shortcut was used.</returns>
    internal bool HandleKey(Key key, bool command)
    {
        if (dialogs.IsOpen)
        {
            // Shortcuts must not change the view behind a dialog.
            return false;
        }

        switch (key)
        {
            case Key.F5:
            {
                tabs.Current?.Run();
                return true;
            }

            case Key.Escape:
            {
                tabs.Current?.Cancel();
                return true;
            }

            case Key.O when command:
            {
                _ = OpenFileAsync();
                return true;
            }

            case Key.N when command:
            {
                NewQuery();
                return true;
            }

            case Key.W when command:
            {
                _ = tabs.CloseCurrentAsync();
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Opens an empty editor for the selected source.</summary>
    internal void NewQuery()
    {
        if (Selected is { } session)
        {
            _ = AddQuery(session, session.StarterSql, null);
        }
        else
        {
            work.Report("Open a database or data file before writing a query.");
        }
    }

    /// <summary>Opens an editor for a relation and runs it.</summary>
    /// <param name="node">Relation.</param>
    internal void QueryRelation(ExplorerNode node)
    {
        if (node.Item is not { } relation)
        {
            return;
        }

        AddQuery(node.Session, node.Session.SelectSql(relation, RelationRows), relation.Name).Run();
    }

    /// <summary>Opens files supplied by the command line, a drop or the operating system.</summary>
    /// <param name="paths">Local paths.</param>
    /// <returns>Completion of opening.</returns>
    internal async Task OpenPathsAsync(IReadOnlyList<string> paths)
    {
        var failures = new List<string>();
        foreach (var path in paths)
        {
            await OpenPathAsync(path);
            if (work.Latest.Value is { IsError: true } failure)
            {
                failures.Add($"{Path.GetFileName(path)}: {failure.Text}");
            }
        }

        if (failures.Count > 0)
        {
            work.Report(new IOException(string.Join(Environment.NewLine, failures)));
        }
    }

    /// <summary>Opens the connection dialog.</summary>
    /// <param name="recent">Server used to fill the form, or null.</param>
    internal void Connect(RecentSource? recent) => _ = ConnectAsync(recent);

    /// <summary>Opens the preferences.</summary>
    internal void ShowSettings()
    {
        var status = Build.Label("Registration applies to your user account only.", Palette.Muted);
        status.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var associate = new CheckBox { Content = "Make this application the default for .dbrx files", IsChecked = settings.State.Value.AssociateFiles };
        associate.Click += (_, _) => _ = AssociateAsync(associate, status);
        var body = new StackPanel { Spacing = Build.Gap };
        body.Children.AddRange([associate, status]);
        _ = dialogs.ShowAsync("Settings", body, null, null);
    }

    /// <summary>Registers the file type at startup and reports anything that needs attention.</summary>
    /// <returns>Completion of the registration.</returns>
    internal async Task RegisterFilesAsync()
    {
        if (!settings.State.Value.AssociateFiles)
        {
            return;
        }

        var result = await FileAssociation.RegisterAsync(CancellationToken.None);
        if (result.State is not AssociationState.AlreadyRegistered)
        {
            work.Report(result.Message);
        }
    }

    /// <summary>Closes every editor and source.</summary>
    /// <returns>Completion of closing.</returns>
    internal async Task CloseAllAsync()
    {
        work.Cancel();
        await tabs.CloseAsync(null);
        foreach (var session in _sessions)
        {
            await Task.Run(() => session.DisposeAsync().AsTask());
        }

        _sessions.Clear();
        await settings.FlushAsync();
    }

    /// <summary>Changes the file association.</summary>
    /// <param name="associate">Preference.</param>
    /// <param name="status">Outcome text.</param>
    /// <returns>Completion of the change.</returns>
    private async Task AssociateAsync(CheckBox associate, TextBlock status)
    {
        var enabled = associate.IsChecked is true;
        settings.Update(current => current with { AssociateFiles = enabled });
        var result = await (enabled ? FileAssociation.RegisterAsync(CancellationToken.None) : FileAssociation.UnregisterAsync(CancellationToken.None));
        status.Text = result.Message;
    }

    /// <summary>Creates an in-memory database.</summary>
    private void CreateMemory()
    {
        _memories++;
        _ = AddAsync(SourceFactory.CreateMemory(_memories), null);
    }

    /// <summary>Creates a database at a chosen path.</summary>
    /// <param name="name">Database type.</param>
    /// <param name="extension">File extension.</param>
    /// <param name="open">Creates and opens the database.</param>
    /// <returns>Completion of creation.</returns>
    private async Task CreateAsync(string name, string extension, Func<string, bool, CancellationToken, Task<IDataSession>> open)
    {
        if (await _files.SaveAsync($"Create a {name}", "database", (name, extension)) is not { } path)
        {
            return;
        }

        await OpenAsync($"Creating {Path.GetFileName(path)}", token => open(path, true, token), new(string.Empty, path));
    }

    /// <summary>Chooses and opens a file.</summary>
    /// <returns>Completion of opening.</returns>
    private async Task OpenFileAsync()
    {
        if (await _files.OpenAsync("Open a database or data file", true) is { } path)
        {
            await OpenPathAsync(path);
        }
    }

    /// <summary>Chooses and opens a folder.</summary>
    /// <returns>Completion of opening.</returns>
    private async Task OpenFolderAsync()
    {
        if (await _files.OpenFolderAsync("Open a folder of data files") is { } path)
        {
            await OpenPathAsync(path);
        }
    }

    /// <summary>Opens a recent source, asking again for server passwords.</summary>
    /// <param name="recent">Recent source.</param>
    private void OpenRecent(RecentSource recent)
    {
        if (recent.IsServer)
        {
            Connect(recent);
        }
        else
        {
            _ = OpenPathAsync(recent.Location);
        }
    }

    /// <summary>Opens a path, or selects it when it is already open.</summary>
    /// <param name="path">Local path.</param>
    /// <returns>Completion of opening.</returns>
    private async Task OpenPathAsync(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (_sessions.Find(session => session.Location == full) is { } open)
        {
            work.Report($"{open.Name} is already open.");
            return;
        }

        await OpenAsync($"Opening {Path.GetFileName(full)}", token => SourceFactory.OpenPathAsync(full, token), new(string.Empty, full));
    }

    /// <summary>Opens a source through the tracker.</summary>
    /// <param name="activity">Description.</param>
    /// <param name="open">Opens the source.</param>
    /// <param name="recent">Recent entry, or null.</param>
    /// <returns>Completion of opening.</returns>
    private async Task OpenAsync(string activity, Func<CancellationToken, Task<IDataSession>> open, RecentSource? recent)
    {
        var (succeeded, session) = await work.RunAsync(activity, open);
        if (succeeded)
        {
            await AddAsync(session!, recent);
        }
    }

    /// <summary>Shows an opened source with an editor.</summary>
    /// <param name="session">Open source.</param>
    /// <param name="recent">Recent entry, or null.</param>
    /// <returns>Completion of the first catalog read.</returns>
    private Task AddAsync(IDataSession session, RecentSource? recent)
    {
        _sessions.Add(session);
        if (recent is not null)
        {
            settings.Update(current => current.WithRecent(recent));
        }

        work.Report(string.Empty);
        return session is FileSession ? AddFileAsync(session) : AddWithEditorAsync();

        Task AddWithEditorAsync()
        {
            _ = AddQuery(session, session.StarterSql, null);
            return explorer.AddAsync(session);
        }
    }

    /// <summary>Shows a file source, previewing it when it holds one table.</summary>
    /// <param name="session">Open source.</param>
    /// <returns>Completion of the first catalog read.</returns>
    private async Task AddFileAsync(IDataSession session)
    {
        await explorer.AddAsync(session);
        if (explorer.OnlyRelation(session) is { } relation)
        {
            QueryRelation(relation);
        }
        else
        {
            _ = AddQuery(session, session.StarterSql, null);
        }
    }

    /// <summary>Opens an editor.</summary>
    /// <param name="session">Source.</param>
    /// <param name="sql">Initial script.</param>
    /// <param name="title">Tab title.</param>
    /// <returns>The editor.</returns>
    private QueryView AddQuery(IDataSession session, string sql, string? title)
    {
        var view = QueryView.Create(session, settings, work, new(() => _ = ImportAsync(session), query => _ = ExportAsync(query), Inspect));
        view.Sql = sql;
        view.CatalogChanged = () => _ = explorer.RefreshAsync(session);
        tabs.Add(view, title);
        return view;
    }

    /// <summary>Shows a complete value, which the grid shortens to one line.</summary>
    /// <param name="name">Column name.</param>
    /// <param name="text">Complete value.</param>
    private void Inspect(string name, string text)
    {
        var body = new TextBox
        {
            Text = text,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            FontFamily = Build.Monospace,
            MinHeight = InspectorHeight,
            MaxHeight = InspectorHeight,
        };
        _ = dialogs.ShowAsync(name, body, null, null);
    }

    /// <summary>Connects through the dialog.</summary>
    /// <param name="recent">Server used to fill the form.</param>
    /// <returns>Completion of the dialog.</returns>
    private async Task ConnectAsync(RecentSource? recent)
    {
        var form = ConnectForm.Create(recent);
        IDataSession? session = null;
        RecentSource? entry = null;
        var connected = await dialogs.ShowAsync("Connect to a server", form, "Connect", async token =>
        {
            if (form.Dialect is not { } dialect)
            {
                var link = form.LinkDetails();
                session = await Task.Run(async () => (IDataSession)await LinkSession.OpenAsync(link, token).ConfigureAwait(false), token);
                return;
            }

            var server = form.Server();
            session = await Task.Run(() => SourceFactory.OpenServerAsync(dialect, server, token), token);
            entry = ConnectForm.Recent(dialect, server);
        });
        if (connected && session is not null)
        {
            await AddAsync(session, entry);
        }
        else if (session is not null)
        {
            await session.DisposeAsync();
        }
    }

    /// <summary>Lists the actions that a source supports.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Menu contents.</returns>
    private List<Control> SessionCommands(IDataSession session)
    {
        var commands = new List<Control>
        {
            Build.Command("New query", () => _ = AddQuery(session, session.StarterSql, null)),
            Build.Command("Refresh", () => _ = explorer.RefreshAsync(session)),
            Build.Command("Import a data file…", () => _ = ImportAsync(session), session.CanImport),
        };
        if (session is NativeSession { File: { } file } native)
        {
            commands.Add(new Separator());
            commands.Add(Build.Command("Merge the change log into the file", () => _ = CheckpointAsync(file)));
            commands.Add(Build.Command("Back up…", () => _ = BackUpAsync(native)));
        }

        commands.Add(new Separator());
        commands.Add(Build.Command($"Close {session.Name}", () => _ = CloseAsync(session)));
        return commands;
    }

    /// <summary>Folds the change log into the database file.</summary>
    /// <param name="file">Open database.</param>
    /// <returns>Completion of the checkpoint.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task CheckpointAsync(DatabaseFile file) =>
        MaintainAsync("Merging the change log", "The change log was merged.", token => NativeMaintenance.CheckpointAsync(file, token));

    /// <summary>Runs maintenance through the tracker.</summary>
    /// <param name="activity">Description.</param>
    /// <param name="outcome">Success message.</param>
    /// <param name="action">Maintenance.</param>
    /// <returns>Completion of maintenance.</returns>
    private async Task MaintainAsync(string activity, string outcome, Func<CancellationToken, Task> action)
    {
        var (succeeded, _) = await work.RunAsync(activity, async token =>
        {
            await action(token).ConfigureAwait(false);
            return true;
        });
        if (succeeded)
        {
            work.Report(outcome);
        }
    }

    /// <summary>Writes a consistent copy of a database.</summary>
    /// <param name="session">Database.</param>
    /// <returns>Completion of the backup.</returns>
    private async Task BackUpAsync(NativeSession session)
    {
        var name = $"{Path.GetFileNameWithoutExtension(session.Location)}-backup";
        if (await _files.SaveAsync($"Back up {session.Name}", name, ("ReactiveDB database", SourceFactory.DatabaseExtension)) is { } path)
        {
            await MaintainAsync("Backing up", $"Backed up to {path}", token => NativeMaintenance.BackUpAsync(session, path, token));
        }
    }

    /// <summary>Checks a database that is not open.</summary>
    /// <returns>Completion of the check.</returns>
    private async Task VerifyAsync()
    {
        if (await _files.OpenAsync("Check a ReactiveDB database", true) is not { } path)
        {
            return;
        }

        var name = Path.GetFileName(path);
        await MaintainAsync($"Checking {name}", $"{name} has no integrity errors.", token => NativeMaintenance.VerifyAsync(path, token));
    }

    /// <summary>Closes a source and its editors.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Completion of closing.</returns>
    private async Task CloseAsync(IDataSession session)
    {
        if (!_sessions.Remove(session))
        {
            return;
        }

        explorer.Remove(session);
        await tabs.CloseAsync(session);
        await MaintainAsync($"Closing {session.Name}", string.Empty, _ => session.DisposeAsync().AsTask());
    }

    /// <summary>Imports a data file as a new table.</summary>
    /// <param name="session">Destination.</param>
    /// <returns>Completion of the import.</returns>
    private async Task ImportAsync(IDataSession session)
    {
        if (await _files.OpenAsync("Import a data file", false) is not { } path)
        {
            return;
        }

        var (opened, source) = await work.RunAsync($"Reading {Path.GetFileName(path)}", async token =>
        {
            var file = await FileSession.OpenAsync(Path.GetFullPath(path), token).ConfigureAwait(false);
            return (Session: file, Relations: await file.BrowseAsync(null, token).ToListAsync(token).ConfigureAwait(false));
        });
        if (!opened)
        {
            return;
        }

        await using var data = source.Session;
        var form = ImportForm.Create(source.Relations);
        long stored = 0;
        var imported = await dialogs.ShowAsync($"Import into {session.Name}", form, "Import", async token =>
        {
            var (relation, table, progress) = (form.Relation, form.Table, new Progress<long>(form.ShowProgress));
            stored = await Task.Run(() => ImportRows.RunAsync(data, relation, session, table, progress, token), token);
        });
        if (!imported)
        {
            return;
        }

        work.Report($"Imported {stored:N0} rows into {form.Table}.");
        await explorer.RefreshAsync(session);
    }

    /// <summary>Runs a query again without a row limit and writes every row to a file.</summary>
    /// <param name="query">Editor.</param>
    /// <returns>Completion of the export.</returns>
    private async Task ExportAsync(QueryView query)
    {
        var sql = query.Current?.Sql ?? query.Sql;
        if (!SqlScript.IsReadOnly(sql))
        {
            work.Report("Only a script made of queries can be exported, because exporting runs it again.");
            return;
        }

        var types = new (string Name, string Extension)[ExportFormat.All.Count];
        for (var index = 0; index < types.Length; index++)
        {
            types[index] = (ExportFormat.All[index].Name, ExportFormat.All[index].Extension);
        }

        if (await _files.SaveAsync("Export every row", "results", types) is not { } path)
        {
            return;
        }

        if (ExportFormat.ForPath(path) is not { } format)
        {
            work.Report($"Choose a supported file type: {string.Join(' ', Array.ConvertAll(types, static type => type.Extension))}");
            return;
        }

        await MaintainAsync($"Exporting {Path.GetFileName(path)}", $"Exported to {path}", async token =>
        {
            var result = await query.Session.ExecuteAsync(sql, token).ConfigureAwait(false);
            await format.SaveAsync(result.Rows ?? throw new InvalidOperationException("The script returned no rows."), path, token).ConfigureAwait(false);
        });
    }
}
