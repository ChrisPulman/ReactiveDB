// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using ReactiveDB.UI.State;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Views;

/// <summary>The complete interface, hosted by a window or by a single-view platform.</summary>
internal sealed class MainView : UserControl, IAsyncDisposable
{
    /// <summary>Initial explorer width.</summary>
    private const double ExplorerWidth = 290;

    /// <summary>Title size of the empty state.</summary>
    private const double TitleSize = 20;

    /// <summary>Space around the toolbar.</summary>
    private static readonly Thickness BarMargin = new(8, 6);

    /// <summary>Child controls and subscriptions.</summary>
    private readonly MultipleDisposable _owned = [];

    /// <summary>User actions.</summary>
    private readonly SourceActions _actions;

    /// <summary>Initializes a new instance of the <see cref="MainView"/> class.</summary>
    /// <param name="actions">User actions.</param>
    private MainView(SourceActions actions) => _actions = actions;

    /// <summary>Gets the user actions.</summary>
    internal SourceActions Actions => _actions;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _actions.CloseAllAsync();
        _owned.Dispose();
    }

    /// <summary>Creates the interface.</summary>
    /// <param name="settings">Preferences.</param>
    /// <returns>The view.</returns>
    internal static MainView Create(SettingsStore settings)
    {
        var work = new WorkTracker();
        var explorer = ExplorerView.Create();
        var dialogs = DialogHost.Create();
        var title = Build.Label("Open a database or data file");
        title.FontSize = TitleSize;
        title.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        var hint = Build.Label("Use New or Open above, or drop files here.", Palette.Muted);
        hint.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        var tabs = QueryTabs.Create(title, hint);
        var view = new MainView(new(settings, work, explorer, tabs, dialogs));
        var status = StatusBar.Create(work);
        var theme = ThemeSwitch.Create(settings);
        _ = work.DisposeWith(view._owned);
        _ = explorer.DisposeWith(view._owned);
        _ = status.DisposeWith(view._owned);
        _ = theme.DisposeWith(view._owned);
        _ = explorer.Activated.Subscribe(view._actions.QueryRelation).DisposeWith(view._owned);
        explorer.Commands = view._actions.Commands;

        var body = new Grid { ColumnDefinitions = new($"{ExplorerWidth},4,*") };
        body.Children.Add(Build.Placed(explorer, 0, 0));
        body.Children.Add(Build.Placed(Build.Paint(new GridSplitter { ResizeDirection = GridResizeDirection.Columns }, BackgroundProperty, Palette.Line), 0, 1));
        body.Children.Add(Build.Placed(tabs, 0, body.ColumnDefinitions.Count - 1));
        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(CreateBar(view._actions, theme), Dock.Top));
        layout.Children.Add(Build.Docked(status, Dock.Bottom));
        layout.Children.Add(body);
        var root = new Panel();
        root.Children.AddRange([layout, dialogs]);
        view.Content = root;
        view.AcceptFiles();
        _ = Build.Paint(view, ForegroundProperty, Palette.Text);
        return Build.Paint(view, BackgroundProperty, Palette.Chrome);
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        var command = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        e.Handled = _actions.HandleKey(e.Key, command);
    }

    /// <summary>Creates the toolbar.</summary>
    /// <param name="actions">User actions.</param>
    /// <param name="theme">Theme switch.</param>
    /// <returns>The bar.</returns>
    private static DockPanel CreateBar(SourceActions actions, ThemeSwitch theme)
    {
        var bar = new DockPanel { Margin = BarMargin, HorizontalSpacing = Build.Gap };
        var right = Build.Row(theme, Build.Action("Settings", "Preferences and file association", actions.ShowSettings));
        bar.Children.Add(Build.Docked(right, Dock.Right));
        bar.Children.Add(Build.Row(
            Menu("New", "Create a database", actions.NewCommands),
            Menu("Open", "Open a database, data file or folder (Ctrl+O)", actions.OpenCommands),
            Build.Action("Connect…", "Connect to a server or database link", () => actions.Connect(null)),
            Build.Action("New query", "Open another editor for the selected source (Ctrl+N)", actions.NewQuery),
            Menu("Database", "Maintenance for the selected source", actions.SelectedCommands)));
        return bar;
    }

    /// <summary>Creates a button whose menu is built when it opens.</summary>
    /// <param name="text">Button text.</param>
    /// <param name="tip">Tooltip.</param>
    /// <param name="commands">Menu contents.</param>
    /// <returns>The button.</returns>
    private static DropDownButton Menu(string text, string tip, Func<IReadOnlyList<Control>> commands)
    {
        var button = new DropDownButton { Content = text, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch };
        button.Click += (_, _) => new MenuFlyout { ItemsSource = commands(), Placement = PlacementMode.BottomEdgeAlignedLeft }.ShowAt(button);
        ToolTip.SetTip(button, tip);
        return button;
    }

    /// <summary>Opens files dropped anywhere on the view.</summary>
    private void AcceptFiles()
    {
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, static (_, e) => e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None);
        DragDrop.AddDropHandler(this, (_, e) =>
        {
            var paths = new List<string>();
            foreach (var item in e.DataTransfer.TryGetFiles() ?? [])
            {
                if (item.TryGetLocalPath() is { } path)
                {
                    paths.Add(path);
                }
            }

            _ = _actions.OpenPathsAsync(paths);
        });
    }
}
