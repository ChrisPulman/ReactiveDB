// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Disposables;

namespace ReactiveDB.UI.Shell;

/// <summary>First steps, recent sources and short guidance, shown while no page is open.</summary>
internal sealed class StartPage : UserControl
{
    /// <summary>Largest width of the content.</summary>
    private const double ContentWidth = 860;

    /// <summary>Width at which the first steps fit on one line.</summary>
    private const double WideWidth = 760;

    /// <summary>Width of one guidance section.</summary>
    private const double GuideWidth = 270;

    /// <summary>First steps on one line of a wide page.</summary>
    private const int WideTiles = 4;

    /// <summary>First steps on one line of a narrow page.</summary>
    private const int NarrowTiles = 2;

    /// <summary>Title text size.</summary>
    private const double TitleSize = 20;

    /// <summary>Space between sections.</summary>
    private const double SectionGap = 18;

    /// <summary>Space around the content.</summary>
    private const double PageMargin = 18;

    /// <summary>Space between cards.</summary>
    private const double CardGap = 10;

    /// <summary>Space between a name and its description.</summary>
    private const double TextGap = 3;

    /// <summary>Column of the location of a recent source.</summary>
    private const int LocationColumn = 2;

    /// <summary>Column of the mark of a missing file.</summary>
    private const int MissingColumn = 3;

    /// <summary>Recent sources on the page. The Open menu lists all of them.</summary>
    private const int RecentCount = 8;

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Page sections.</summary>
    private readonly StackPanel _sections = new() { Spacing = SectionGap, MaxWidth = ContentWidth, Margin = new(PageMargin) };

    /// <summary>Buttons for first steps.</summary>
    private readonly Grid _tiles = new() { ColumnSpacing = CardGap, RowSpacing = CardGap };

    /// <summary>Guidance sections.</summary>
    private readonly Grid _guides = new() { ColumnSpacing = SectionGap, RowSpacing = SectionGap };

    /// <summary>Creates the buttons again.</summary>
    private readonly Rebuilder _buttons;

    /// <summary>Ignores a click that was meant for a recent source that has just moved.</summary>
    private readonly AimGuard _aim;

    /// <summary>Subscriptions while the page is on the screen.</summary>
    private MultipleDisposable? _subscriptions;

    /// <summary>Latest list of recent sources.</summary>
    private IReadOnlyList<RecentSource>? _recent;

    /// <summary>Initializes a new instance of the <see cref="StartPage"/> class.</summary>
    /// <param name="shell">Application.</param>
    private StartPage(AppShell shell)
    {
        _shell = shell;
        _buttons = Rebuilder.Create(this);
        _aim = AimGuard.Create(this);
    }

    /// <summary>Gets or sets the time that people need to notice that a recent source has moved.</summary>
    internal TimeSpan ReactionTime
    {
        get => _aim.ReactionTime;
        set => _aim.ReactionTime = value;
    }

    /// <summary>Creates the page.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The page, which builds its content when it is shown.</returns>
    internal static StartPage Create(AppShell shell)
    {
        var page = new StartPage(shell);
        page.Content = new ScrollViewer { Content = page._sections, Focusable = false };
        AutomationProperties.SetName(page, "Start");
        return page;
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _subscriptions =
        [
            _shell.Settings.State.Subscribe(OnSettings),
            _shell.Sources.Added.Subscribe(_ => Refresh()),
            _shell.Sources.Removed.Subscribe(_ => Refresh()),
        ];
        Refresh();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _subscriptions?.Dispose();
        _subscriptions = null;
    }

    /// <inheritdoc/>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        ArrangeSections();
    }

    /// <summary>Places controls into columns of the same width.</summary>
    /// <param name="grid">Grid with controls.</param>
    /// <param name="columns">Number of columns.</param>
    private static void Arrange(Grid grid, int columns)
    {
        grid.ColumnDefinitions = [];
        grid.RowDefinitions = [];
        for (var column = 0; column < columns; column++)
        {
            grid.ColumnDefinitions.Add(new(GridLength.Star));
        }

        for (var index = 0; index < grid.Children.Count; index++)
        {
            if (index % columns == 0)
            {
                grid.RowDefinitions.Add(new(GridLength.Auto));
            }

            _ = Build.Placed(grid.Children[index], index / columns, index % columns);
        }
    }

    /// <summary>Creates a section heading.</summary>
    /// <param name="text">Text.</param>
    /// <param name="level">Heading level.</param>
    /// <returns>The heading.</returns>
    private static TextBlock Heading(string text, int level)
    {
        var heading = Build.Text(text);
        heading.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetHeadingLevel(heading, level);
        return heading;
    }

    /// <summary>Creates a large button.</summary>
    /// <param name="icon">Shape.</param>
    /// <param name="title">Button text.</param>
    /// <param name="text">What it opens.</param>
    /// <param name="click">Action.</param>
    /// <returns>The button.</returns>
    private static Button Tile(Geometry icon, string title, string text, Action click)
    {
        var button = Build.Action(title, text, click);
        var name = Build.Label(title);
        name.FontWeight = FontWeight.SemiBold;
        var content = new StackPanel { Spacing = TextGap };
        content.Children.AddRange([Build.Row(Build.Icon(icon, Palette.Accent), name), Build.Text(text, Palette.Muted)]);
        button.Content = content;
        button.Padding = new(CardGap);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.VerticalContentAlignment = VerticalAlignment.Top;
        ToolTip.SetTip(button, null);
        AutomationProperties.SetName(button, title);
        AutomationProperties.SetHelpText(button, text);
        AutomationProperties.SetHelpText(button, text);
        return button;
    }

    /// <summary>Marks a recent file that no longer exists.</summary>
    /// <param name="recent">Recent source.</param>
    /// <param name="missing">Label that is shown for a missing file.</param>
    /// <returns>Completion of the check, which can take long for a network drive.</returns>
    private static async Task CheckAsync(RecentSource recent, TextBlock missing) => missing.IsVisible = !await Task.Run(() => Path.Exists(recent.Location));

    /// <summary>Rebuilds the page when the recent sources have changed.</summary>
    /// <param name="settings">Preferences.</param>
    private void OnSettings(Settings settings)
    {
        if (!ReferenceEquals(settings.Recent, _recent))
        {
            Refresh();
        }
    }

    /// <summary>Selects the number of columns for the current width.</summary>
    private void ArrangeSections()
    {
        var width = Math.Min(Bounds.Width, ContentWidth);
        Arrange(_tiles, width < WideWidth ? NarrowTiles : WideTiles);
        Arrange(_guides, Math.Max(1, (int)(width / GuideWidth)));
    }

    /// <summary>Creates the content again. The user stays at the same button.</summary>
    private void Refresh()
    {
        var earlier = _recent;
        _recent = _shell.Settings.State.Value.Recent;
        _buttons.Run(CreateContent);

        // A source that has opened late takes the first place. Whoever removes one after the other needs no pause.
        if (earlier is not null && !ReferenceEquals(earlier, _recent) && _recent.Count >= earlier.Count)
        {
            _aim.Renew();
        }
    }

    /// <summary>Creates the content.</summary>
    private void CreateContent()
    {
        var title = Heading("What would you like to do?", 1);
        title.FontSize = TitleSize;
        var hint = Build.Text("Choose a first step, or drop files anywhere in this window.", Palette.Muted);
        var head = new StackPanel { Spacing = Build.Gap };
        head.Children.AddRange([title, hint]);
        _tiles.Children.Clear();
        AddTile(Icons.Schema, "Open", "A database, data file or folder", CommandIds.OpenFile);
        AddTile(Icons.Database, "New database", "An empty database file", CommandIds.NewDatabase);
        AddTile(Icons.Server, "Connect", "A database server", CommandIds.Connect);
        AddTile(Icons.Table, "Try sample data", "A small shop to explore", CommandIds.Sample);
        _guides.Children.Clear();
        foreach (var guide in StartGuide.All)
        {
            if (CreateGuide(guide) is { } section)
            {
                _guides.Children.Add(section);
            }
        }

        ArrangeSections();
        _sections.Children.Clear();
        _sections.Children.AddRange([head, _tiles]);
        if (_recent is { Count: > 0 } recent)
        {
            _sections.Children.Add(CreateRecent(recent));
        }

        foreach (var create in _shell.StartSections)
        {
            _sections.Children.Add(create());
        }

        _sections.Children.Add(_guides);
    }

    /// <summary>Adds a first step when its command exists.</summary>
    /// <param name="icon">Shape.</param>
    /// <param name="title">Action.</param>
    /// <param name="text">What it opens.</param>
    /// <param name="id">Command.</param>
    private void AddTile(Geometry icon, string title, string text, string id)
    {
        if (_shell.Commands.Find(id) is not null)
        {
            _tiles.Children.Add(Tile(icon, title, text, () => _ = _shell.Commands.RunAsync(id)));
        }
    }

    /// <summary>Creates a guidance section.</summary>
    /// <param name="guide">Section.</param>
    /// <returns>The section, or null when no command belongs to it.</returns>
    private StackPanel? CreateGuide(StartGuide guide)
    {
        var actions = new WrapPanel { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };
        foreach (var command in _shell.Commands.All)
        {
            if ((command.Roles & guide.Role) != 0)
            {
                actions.Children.Add(Build.Action(command.Title, command.Tip.Length == 0 ? command.Title : command.Tip, () => _ = _shell.Commands.RunAsync(command, _shell.Target)));
            }
        }

        if (actions.Children.Count == 0)
        {
            return null;
        }

        var section = new StackPanel { Spacing = Build.Gap };
        section.Children.AddRange([Heading(guide.Title, Build.SectionLevel), Build.Text(guide.Text, Palette.Muted), actions]);
        return section;
    }

    /// <summary>Lists the recent sources.</summary>
    /// <param name="recent">Recent sources, newest first.</param>
    /// <returns>The list.</returns>
    private StackPanel CreateRecent(IReadOnlyList<RecentSource> recent)
    {
        var list = new StackPanel();
        list.Children.Add(Heading("Recent", Build.SectionLevel));
        for (var index = 0; index < Math.Min(recent.Count, RecentCount); index++)
        {
            list.Children.Add(CreateRecent(recent[index]));
        }

        return list;
    }

    /// <summary>Creates the line of a recent source.</summary>
    /// <param name="recent">Recent source.</param>
    /// <returns>The line.</returns>
    private DockPanel CreateRecent(RecentSource recent)
    {
        var missing = Build.Label("not found", Palette.Danger);
        missing.IsVisible = false;
        var open = Build.Action(recent.Name, recent.Place, () => _ = _shell.Sources.OpenRecentAsync(recent));
        var text = new Grid { ColumnDefinitions = new("Auto,Auto,*,Auto"), ColumnSpacing = Build.Gap };
        text.Children.Add(Build.Icon(recent.IsServer ? Icons.Server : Icons.Database, Palette.Muted));
        text.Children.Add(Build.Placed(Build.Label(recent.Name), 0, 1));
        text.Children.Add(Build.Placed(Build.Label(recent.Place, Palette.Muted), 0, LocationColumn));
        text.Children.Add(Build.Placed(missing, 0, MissingColumn));
        open.Content = text;
        open.Background = Brushes.Transparent;
        open.BorderThickness = default;
        open.HorizontalAlignment = HorizontalAlignment.Stretch;
        open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        AutomationProperties.SetName(open, $"Open {recent.Name}, {recent.Place}");
        var remove = Build.IconAction(Icons.Close, $"Remove {recent.Name} from this list", () => _shell.Settings.Update(current => current.WithoutRecent(recent)));
        var line = new DockPanel();
        line.Children.Add(Build.Docked(remove, Dock.Right));
        line.Children.Add(open);
        if (!recent.IsServer)
        {
            _ = CheckAsync(recent, missing);
        }

        return line;
    }
}
