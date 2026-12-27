// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>The toolbar. In a narrow window its secondary actions move into a menu.</summary>
internal sealed class ShellBar : UserControl, IDisposable
{
    /// <summary>Width below which secondary actions move into the menu.</summary>
    private const double CompactWidth = 930;

    /// <summary>Space around the toolbar.</summary>
    private static readonly Thickness BarMargin = new(8, 6);

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Theme buttons.</summary>
    private readonly ThemeSwitch _theme;

    /// <summary>Controls of a wide window.</summary>
    private readonly List<Control> _wide = [];

    /// <summary>Opens the actions that do not fit.</summary>
    private readonly Button _more;

    /// <summary>Update button kept outside the overflow actions.</summary>
    private Updates.UpdateButton? _update;

    /// <summary>Initializes a new instance of the <see cref="ShellBar"/> class.</summary>
    /// <param name="shell">Application.</param>
    private ShellBar(AppShell shell)
    {
        _shell = shell;
        _theme = ThemeSwitch.Create(shell.Settings);
        _more = Build.IconAction(Icons.More, "More actions", ShowMore);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose()
    {
        _update?.Dispose();
        _theme.Dispose();
    }

    /// <summary>Creates the toolbar.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The bar.</returns>
    internal static ShellBar Create(AppShell shell)
    {
        var bar = new ShellBar(shell);
        var search = bar.Button(CommandIds.Palette, "Search commands");
        search.Content = Build.Row(Build.Icon(Icons.Search, Palette.Muted), Build.Label("Search commands"));
        var connect = bar.Button(CommandIds.Connect, "Connect…");
        var database = Menu("Database", "Actions for the selected source", bar.SourceItems);
        var tools = Menu("Tools", "Settings and other tools", () => shell.Commands.Menu(CommandPlaces.ToolsMenu, shell.Target));
        var settings = Build.IconAction(Icons.Settings, "Preferences", () => _ = shell.Commands.RunAsync(CommandIds.Settings));
        var explorer = Build.IconAction(Icons.Panel, "Show or hide the explorer (Ctrl+B)", () => _ = shell.Commands.RunAsync(CommandIds.Explorer));
        bar._wide.AddRange([connect, database, tools, bar._theme, settings]);
        var left = Build.Row(
            Menu("New", "Create a database or table", () => shell.Commands.Menu(CommandPlaces.NewMenu, shell.Target)),
            Menu("Open", "Open a database, data file or folder (Ctrl+O)", () => shell.Commands.Menu(CommandPlaces.OpenMenu, shell.Target)),
            connect,
            bar.Button(CommandIds.NewQuery, "New query"),
            database,
            tools,
            search);
        var right = Build.Row(explorer, bar._theme, settings, bar._more);
        var updates = Updates.UpdateButton.Create(shell);
        right.Children.Insert(0, updates);
        bar._update = updates;
        right.HorizontalAlignment = HorizontalAlignment.Right;
        var layout = new Grid { Margin = BarMargin, ColumnSpacing = Build.Gap, ColumnDefinitions = new("*,Auto") };
        Grid.SetColumn(right, 1);
        layout.Children.Add(left);
        layout.Children.Add(right);
        bar.Content = layout;
        return bar;
    }

    /// <inheritdoc/>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        var compact = e.NewSize.Width < CompactWidth;
        _more.IsVisible = compact;
        foreach (var control in _wide)
        {
            control.IsVisible = !compact;
        }
    }

    /// <summary>Creates a button whose menu is built when it opens.</summary>
    /// <param name="text">Button text.</param>
    /// <param name="tip">Tooltip.</param>
    /// <param name="items">Menu contents.</param>
    /// <returns>The button.</returns>
    private static DropDownButton Menu(string text, string tip, Func<List<Control>> items)
    {
        var button = new DropDownButton { Content = text, VerticalAlignment = VerticalAlignment.Stretch };
        button.Click += (_, _) => new MenuFlyout { ItemsSource = items(), Placement = PlacementMode.BottomEdgeAlignedLeft }.ShowAt(button);
        ToolTip.SetTip(button, Gestures.Local(tip));
        return button;
    }

    /// <summary>Creates a button that runs a command.</summary>
    /// <param name="id">Command.</param>
    /// <param name="text">Button text.</param>
    /// <returns>The button.</returns>
    private Button Button(string id, string text)
    {
        var command = _shell.Commands.Find(id);
        var tip = command?.Tip is { Length: > 0 } sentence ? sentence : text;
        var button = Build.Action(text, command is { Keys: { Length: > 0 } keys } ? $"{tip} ({keys})" : tip, () => _ = _shell.Commands.RunAsync(id));
        Avalonia.Automation.AutomationProperties.SetName(button, text);
        return button;
    }

    /// <summary>Lists the actions of the selected source below its name.</summary>
    /// <returns>Menu contents.</returns>
    private List<Control> SourceItems()
    {
        var target = _shell.Target with { Item = null };
        var items = _shell.Commands.Menu(CommandPlaces.SourceMenu, target);
        if (target.Session is { } session)
        {
            var name = new MenuItem { Header = Build.Label(session.Name, Palette.Muted), IsEnabled = false };
            Avalonia.Automation.AutomationProperties.SetName(name, session.Name);
            items.InsertRange(0, [name, new Separator()]);
        }

        return items;
    }

    /// <summary>Opens the actions that do not fit in the bar.</summary>
    private void ShowMore()
    {
        var target = _shell.Target;
        var themes = new List<Control>();
        foreach (var choice in Enum.GetValues<ThemeChoice>())
        {
            var item = Build.Command(choice is ThemeChoice.System ? "Same as the system" : choice.ToString(), () => _shell.Settings.Update(current => current with { Theme = choice }));
            item.ToggleType = MenuItemToggleType.Radio;
            item.IsChecked = _shell.Settings.State.Value.Theme == choice;
            themes.Add(item);
        }

        var items = new List<Control>
        {
            Build.Command("Connect…", () => _ = _shell.Commands.RunAsync(CommandIds.Connect)),
            new Separator(),
            new MenuItem { Header = "Database", ItemsSource = SourceItems() },
            new MenuItem { Header = "Tools", ItemsSource = _shell.Commands.Menu(CommandPlaces.ToolsMenu, target) },
            new MenuItem { Header = "Theme", ItemsSource = themes },
        };
        new MenuFlyout { ItemsSource = items, Placement = PlacementMode.BottomEdgeAlignedRight }.ShowAt(_more);
    }
}
