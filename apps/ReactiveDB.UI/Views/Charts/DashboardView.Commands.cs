// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <content>Menus and dialogs of the board.</content>
internal sealed partial class DashboardView
{
    /// <summary>Asks for another name.</summary>
    /// <returns>A task that completes when the dashboard has the name or the dialog is closed.</returns>
    internal async Task RenameAsync()
    {
        var earlier = Dashboard.Name;
        var values = await FormDialog.ShowAsync(_shell, DashboardForms.Name("Rename dashboard", "Rename", earlier, _store));
        var name = values?.Text(DashboardForms.NameField).Trim() ?? earlier;
        if (name == earlier)
        {
            return;
        }

        // The page belongs to the earlier name, also when only the case is different. It goes at once, because a tile that changes while the file is written would be lost.
        var closing = CloseAsync();
        try
        {
            await _store.RenameAsync(earlier, name);
        }
        catch (Exception exception)
        {
            _shell.Work.Report(exception);
        }

        await closing;
        _open(name);
    }

    /// <summary>Asks for changed settings of a tile.</summary>
    /// <param name="tile">Tile.</param>
    /// <returns>A task that completes when the tile is stored or the dialog is closed.</returns>
    private async Task EditAsync(DashboardTile tile)
    {
        if (await FormDialog.ShowAsync(_shell, DashboardForms.Tile("Edit tile", "Save", tile, _sources, Statements(), [])) is { } values)
        {
            await StoreAsync(Dashboard.With(DashboardForms.Read(tile, values)), tile.Id);
        }
    }

    /// <summary>Removes a tile after a question.</summary>
    /// <param name="tile">Tile.</param>
    /// <returns>A task that completes when the tile is removed or kept.</returns>
    private async Task RemoveAsync(DashboardTile tile)
    {
        if (!await _shell.Dialogs.ConfirmAsync("Remove tile", $"Remove \"{tile.Title}\" from this dashboard? The data stays unchanged.", "Remove", true))
        {
            return;
        }

        // The tile disappears at once. The user can be somewhere else when the file is written.
        var saving = StoreAsync(Dashboard.Without(tile.Id), null);
        FocusTiles();
        await saving;
    }

    /// <summary>Opens the query of a tile in an editor.</summary>
    /// <param name="tile">Tile.</param>
    /// <returns>A task that completes when the editor is open.</returns>
    private Task OpenQueryAsync(DashboardTile tile)
    {
        if (FindSource(tile.Source) is { } session)
        {
            _shell.OpenEditor?.Invoke(session, tile.Sql, tile.Title);
            return Task.CompletedTask;
        }

        return ConnectAsync(tile);
    }

    /// <summary>Opens the source of a tile.</summary>
    /// <param name="tile">Tile.</param>
    /// <returns>A task that completes when the source is open.</returns>
    private async Task ConnectAsync(DashboardTile tile)
    {
        foreach (var recent in _shell.Settings.State.Value.Recent)
        {
            if (!tile.Source.Fits(recent))
            {
                continue;
            }

            await _shell.Sources.OpenRecentAsync(recent);
            return;
        }

        if (File.Exists(tile.Source.Location))
        {
            _ = await _shell.Sources.OpenPathAsync(tile.Source.Location);
            return;
        }

        var name = $"\"{tile.Source.Name}\" ({tile.Source.Adapter})";
        await _shell.Dialogs.MessageAsync("Open source", $"{name} is not in the list of recent sources. Open it yourself, or edit the tile and choose another source.");
    }

    /// <summary>Lists the statements of open editors.</summary>
    /// <returns>Titles and statements that only read data.</returns>
    private List<(string Name, string Sql)> Statements()
    {
        var statements = new List<(string Name, string Sql)>();
        foreach (var page in _shell.Pages.Items)
        {
            if (page is IRowsOwner { Offer: { Parameters: null or { Count: 0 } } offer } && TileQuery.Problem(offer.Session, offer.Sql) is null)
            {
                statements.Add(($"{page.Title.Value.Text}, {offer.Session.Name}", offer.Sql));
            }
        }

        return statements;
    }

    /// <summary>Opens the list of dashboards.</summary>
    private void OpenSwitch()
    {
        var entries = new List<Control>();
        foreach (var name in _store.Names)
        {
            var entry = Build.Command(MenuText(name), () => _open(name), name != Dashboard.Name);
            entries.Add(entry);
        }

        if (entries.Count != 0)
        {
            entries.Add(new Separator());
        }

        entries.Add(Build.Command("New dashboard…", () => _ = CreateAsync()));
        new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft, ItemsSource = entries }.ShowAt(_switch);
    }

    /// <summary>Opens the menu of the dashboard.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void OpenMenu() => new MenuFlyout
    {
        Placement = PlacementMode.BottomEdgeAlignedRight,
        ItemsSource = new Control[]
        {
            Build.Command("New dashboard…", () => _ = CreateAsync()),
            Build.Command("Rename…", () => _ = RenameAsync()),
            new Separator(),
            Build.Command("Import from a file…", () => _ = ImportAsync()),
            Build.Command("Export to a file…", () => _ = ExportAsync()),
            new Separator(),
            Build.Command("Delete dashboard…", () => _ = DeleteAsync()),
        },
    }.ShowAt(_more);

    /// <summary>Asks for the name of a new dashboard.</summary>
    /// <returns>A task that completes when the page is open or the dialog is closed.</returns>
    private async Task CreateAsync()
    {
        if (await FormDialog.ShowAsync(_shell, DashboardForms.Name("New dashboard", "Create", _store.Unused(DashboardStore.FirstName), _store)) is { } values)
        {
            await OpenAsync(new(values.Text(DashboardForms.NameField).Trim(), []));
        }
    }

    /// <summary>Reads a dashboard from a file.</summary>
    /// <returns>A task that completes when the page is open or the dialog is closed.</returns>
    private async Task ImportAsync()
    {
        if (await _shell.Files.OpenAsync("Import dashboard", [("Dashboard", [$"*{Dashboard.Extension}"])]) is not { } path)
        {
            return;
        }

        try
        {
            var dashboard = await Task.Run(() => DashboardStore.ReadAsync(path, CancellationToken.None));
            await OpenAsync(dashboard with { Name = _store.Unused(dashboard.Name) });
        }
        catch (Exception exception)
        {
            _shell.Work.Report(exception);
        }
    }

    /// <summary>Writes the dashboard to a file.</summary>
    /// <returns>A task that completes when the file is written or the dialog is closed.</returns>
    private async Task ExportAsync()
    {
        if (await _shell.Files.SaveAsync("Export dashboard", Dashboard.Name + Dashboard.Extension, ("Dashboard", Dashboard.Extension)) is not { } path)
        {
            return;
        }

        try
        {
            var dashboard = Dashboard;
            await Task.Run(() => DashboardStore.WriteAsync(dashboard, path, CancellationToken.None));
            _shell.Work.Report($"Dashboard saved as {Path.GetFileName(path)}. The file has no passwords.");
        }
        catch (Exception exception)
        {
            _shell.Work.Report(exception);
        }
    }

    /// <summary>Deletes the dashboard after a question.</summary>
    /// <returns>A task that completes when the dashboard is deleted or kept.</returns>
    private async Task DeleteAsync()
    {
        if (!await _shell.Dialogs.ConfirmAsync("Delete dashboard", $"Delete \"{Dashboard.Name}\" with {StatusText.Count(Dashboard.Tiles.Count, "tile")}? The data stays unchanged.", "Delete", true))
        {
            return;
        }

        // The page goes at once, because a tile that changes while the file is removed would bring the dashboard back.
        var closing = CloseAsync();
        try
        {
            await _store.DeleteAsync(Dashboard.Name);
        }
        catch (Exception exception)
        {
            _shell.Work.Report(exception);
        }

        await closing;
    }

    /// <summary>Stores a dashboard and opens its page.</summary>
    /// <param name="dashboard">Dashboard.</param>
    /// <returns>A task that completes when the file is written.</returns>
    private async Task OpenAsync(Dashboard dashboard)
    {
        await StoreAsync(dashboard, null);
        _open(dashboard.Name);
    }

    /// <summary>Closes the page of this view.</summary>
    /// <returns>A task that completes when the page is closed.</returns>
    private async Task CloseAsync()
    {
        foreach (var page in _shell.Pages.Items)
        {
            if (!ReferenceEquals(page.View, this))
            {
                continue;
            }

            _ = await _shell.Pages.CloseAsync(page);
            return;
        }
    }
}
