// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Features.Charts;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Charts;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Features;

/// <summary>Shows live tiles with the results of queries.</summary>
internal static class DashboardFeature
{
    /// <summary>Command that opens the dashboard.</summary>
    internal const string Open = "dashboard";

    /// <summary>Command that adds the number of rows of a table.</summary>
    internal const string Count = "dashboard-count";

    /// <summary>Requirement of rows.</summary>
    private const string NeedsRows = "Run a single query that only reads data.";

    /// <summary>Registers the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var store = new DashboardStore(shell.Settings.Folder is { } folder ? Path.Combine(folder, DashboardStore.FolderName) : null);

        shell.Commands.Register(
            new AppCommand(Open, "Dashboard", CommandGroup.Analyze, target => OpenAsync(target.Shell, store))
            {
                Tip = "Open the live dashboard with numbers, charts and tables from your queries",
                Gesture = new(Key.B, KeyModifiers.Control | KeyModifiers.Shift),
                IsGlobal = true,
                Places = CommandPlaces.ToolsMenu,
            },
            new AppCommand(CommandIds.AddToDashboard, "Add to dashboard…", CommandGroup.Analyze, target => AddAsync(target, store))
            {
                Tip = "Show the rows of this page as a live tile on a dashboard",
                Applies = static target => target.Offer is { Parameters: null or { Count: 0 } } offer && TileQuery.Problem(offer.Session, offer.Sql) is null,
                Requirement = NeedsRows,
                Places = CommandPlaces.ToolsMenu | CommandPlaces.PageMenu,
            },
            new AppCommand(Count, "Add row count to dashboard…", CommandGroup.Analyze, target => CountAsync(target, store))
            {
                Tip = "Watch the number of rows of this table on a dashboard",
                NeedsSource = true,
                Applies = static target => target.Relation is not null,
                Requirement = "Select a table or view.",
                Places = CommandPlaces.RelationMenu,
            });
    }

    /// <summary>Opens the dashboard that was used last.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="store">Stored dashboards.</param>
    /// <returns>A task that completes when the page is open.</returns>
    private static async Task OpenAsync(AppShell shell, DashboardStore store)
    {
        await LoadAsync(shell, store);
        _ = DashboardPage.Open(shell, store, store.Latest);
    }

    /// <summary>Adds the rows of a page.</summary>
    /// <param name="target">Page with rows.</param>
    /// <param name="store">Stored dashboards.</param>
    /// <returns>A task that completes when the tile is stored or the dialog is closed.</returns>
    private static Task AddAsync(CommandTarget target, DashboardStore store)
    {
        var offer = target.Offer!;
        var settings = Chart(target.Page!);
        var kind = (settings, offer.Rows) switch
        {
            (not null, _) => TileKind.Chart,
            (_, { Count: 1 }) => TileKind.Number,
            _ => TileKind.Table,
        };
        var size = DashboardForms.Size(kind);
        var title = offer.Relation?.Name ?? target.Page!.Title.Value.Text;
        return StoreAsync(target.Shell, store, new(DashboardTile.NewId(), title, kind, TileSource.Of(offer.Session), offer.Sql.Trim(), settings, size, size));
    }

    /// <summary>Adds the number of rows of a table.</summary>
    /// <param name="target">Table.</param>
    /// <param name="store">Stored dashboards.</param>
    /// <returns>A task that completes when the tile is stored or the dialog is closed.</returns>
    private static Task CountAsync(CommandTarget target, DashboardStore store)
    {
        var relation = target.Relation!;
        var sql = $"SELECT count(*) AS row_count FROM {target.Source.Dialect.Relation(relation)}";
        return StoreAsync(target.Shell, store, new(DashboardTile.NewId(), $"Rows of {relation.Name}", TileKind.Number, TileSource.Of(target.Source), sql));
    }

    /// <summary>Asks for the dashboard and stores the tile.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="store">Stored dashboards.</param>
    /// <param name="tile">Suggested tile.</param>
    /// <returns>A task that completes when the tile is stored or the dialog is closed.</returns>
    private static async Task StoreAsync(AppShell shell, DashboardStore store, DashboardTile tile)
    {
        await LoadAsync(shell, store);
        var names = new List<string>(store.Names);
        _ = names.Remove(store.Latest);
        names.Insert(0, store.Latest);
        if (await FormDialog.ShowAsync(shell, DashboardForms.Tile("Add to dashboard", "Add tile", tile, shell.Sources.Items, [], names)) is not { } values)
        {
            return;
        }

        var dashboard = store.Find(values.Text(DashboardForms.NameField).Trim());
        var name = dashboard.Name;
        await store.SaveAsync(dashboard.With(DashboardForms.Read(tile, values)));
        store.Use(name);
        shell.Work.Report($"Added a tile to \"{name}\". Press {shell.Commands.Find(Open)!.Keys} to open it.");
    }

    /// <summary>Reads the stored dashboards once.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="store">Stored dashboards.</param>
    /// <returns>A task that completes when the dashboards are known.</returns>
    private static async Task LoadAsync(AppShell shell, DashboardStore store)
    {
        if (await store.LoadAsync() is { Count: > 0 } damaged)
        {
            shell.Work.Report(new InvalidDataException($"These dashboard files are damaged and were left out: {string.Join(", ", damaged)}."));
        }
    }

    /// <summary>Finds the chart that a page shows now.</summary>
    /// <param name="page">Page.</param>
    /// <returns>Its settings, or null without a visible chart.</returns>
    private static ChartSettings? Chart(IPage page)
    {
        foreach (var visual in page.View.GetVisualDescendants())
        {
            if (visual is ChartPane { IsEffectivelyVisible: true } pane)
            {
                return pane.Settings;
            }
        }

        return null;
    }
}
