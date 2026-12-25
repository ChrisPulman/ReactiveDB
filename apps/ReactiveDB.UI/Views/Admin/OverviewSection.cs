// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views.Admin;

/// <summary>Shows the size, health and contents of a source and leads to its lists and commands.</summary>
internal sealed class OverviewSection : ISection, IOverviewActions
{
    /// <summary>Width that fits two parts side by side.</summary>
    private const double WideWidth = 900;

    /// <summary>Largest width of the content.</summary>
    private const double ContentWidth = 1300;

    /// <summary>Space between parts.</summary>
    private const double PartGap = 12;

    /// <summary>Size of the source name.</summary>
    private const double NameSize = 20;

    /// <summary>Space around the content.</summary>
    private static readonly Thickness ContentMargin = new(18, 14);

    /// <summary>Age after which a page that becomes visible again reads everything again.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(10);

    /// <summary>Page and source.</summary>
    private readonly SectionContext _context;

    /// <summary>Parts, lists and commands of the source.</summary>
    private readonly AdminProfile _profile;

    /// <summary>Scrolls the page.</summary>
    private readonly ScrollViewer _view = new();

    /// <summary>Parts of the page.</summary>
    private readonly List<OverviewPartView> _parts = [];

    /// <summary>Holds the parts.</summary>
    private readonly Grid _grid = new() { ColumnSpacing = PartGap, RowSpacing = PartGap };

    /// <summary>Buttons of commands.</summary>
    private readonly WrapPanel _commands = new() { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>Creates the buttons again when other commands can run.</summary>
    private readonly Rebuilder _buttons;

    /// <summary>Tells when the page can be out of date.</summary>
    private readonly SectionWatch _watch;

    /// <summary>Stops the present read.</summary>
    private CancellationTokenSource? _loading;

    /// <summary>Time of the last read.</summary>
    private DateTimeOffset _read = DateTimeOffset.MinValue;

    /// <summary>Whether two parts stand side by side, or null before the first layout.</summary>
    private bool? _wide;

    /// <summary>Initializes a new instance of the <see cref="OverviewSection"/> class.</summary>
    /// <param name="context">Page and source.</param>
    /// <param name="profile">Parts, lists and commands of the source.</param>
    private OverviewSection(SectionContext context, AdminProfile profile)
    {
        _context = context;
        _profile = profile;
        _watch = SectionWatch.Create(context, _view, Update);
        _buttons = Rebuilder.Create(_commands);
    }

    /// <inheritdoc/>
    public Control View => _view;

    /// <summary>Gets the reads that are running, so that tests can wait for them.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    /// <inheritdoc/>
    public void Focus() => _ = _commands.Children[0].Focus();

    /// <inheritdoc/>
    public void Show(bool isVisible)
    {
        _watch.Select(isVisible);
        if (isVisible)
        {
            Update();
        }
    }

    /// <inheritdoc/>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        if (key is not Key.F5 || modifiers is not KeyModifiers.None)
        {
            return false;
        }

        Refresh();
        return true;
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        _watch.Dispose();
        Stop();
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public void ShowReport(string report)
    {
        if (_profile.SectionOf(report) is { } section
            && _context.Shell.OpenSource(_context.Session, section)?.Current is ReportSection lists)
        {
            lists.Select(report);
        }
    }

    /// <inheritdoc/>
    public string? TitleOf(string command)
    {
        var target = new CommandTarget(_context.Shell, _context.Session);
        return _context.Shell.Commands.Find(command) is { } found && found.IsReady(target) ? found.TitleOf(target) : null;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void RunCommand(string command) => _ = _context.Shell.Commands.RunAsync(command, new(_context.Shell, _context.Session));

    /// <inheritdoc/>
    public void Run(AdminAction action, AdminRow row) => _ = action.RunAsync(new(_context, row, _watch.Invalidate));

    /// <summary>Creates the overview of a source.</summary>
    /// <param name="context">Page and source.</param>
    /// <param name="profile">Parts, lists and commands of the source.</param>
    /// <returns>The section.</returns>
    internal static OverviewSection Create(SectionContext context, AdminProfile profile)
    {
        var section = new OverviewSection(context, profile);
        foreach (var part in profile.Parts)
        {
            section._parts.Add(OverviewPartView.Create(part, section));
        }

        section._view.Content = section.CreateLayout();
        section._view.SizeChanged += (_, e) => section.Arrange(e.NewSize.Width >= WideWidth);
        return section;
    }

    /// <summary>Reads every part again.</summary>
    internal void Refresh()
    {
        Stop();
        _watch.Restart();
        _loading = new();
        _read = TimeProvider.System.GetUtcNow();
        ShowCommands();
        var token = _loading.Token;
        Loading = Task.WhenAll(_parts.ConvertAll(part => part.LoadAsync(token)));
    }

    /// <summary>Reads every part again when the source has changed or the page is old.</summary>
    private void Update()
    {
        if (_watch.IsStale || TimeProvider.System.GetUtcNow() - _read > Fresh)
        {
            Refresh();
        }
    }

    /// <summary>Stops the present read.</summary>
    private void Stop()
    {
        _loading?.Cancel();
        _loading?.Dispose();
        _loading = null;
    }

    /// <summary>Lays out the page.</summary>
    /// <returns>The content.</returns>
    private StackPanel CreateLayout()
    {
        var session = _context.Session;
        var name = Build.Text(session.Name);
        name.FontSize = NameSize;
        name.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetHeadingLevel(name, 1);
        var content = new StackPanel { Margin = ContentMargin, Spacing = PartGap, MaxWidth = ContentWidth };
        content.Children.AddRange([name, Build.Text(session.Location == session.Name ? session.Adapter : $"{session.Adapter}  ·  {session.Location}", Palette.Muted), _commands, _grid]);
        foreach (var part in _parts)
        {
            _grid.Children.Add(part);
        }

        AutomationProperties.SetName(_commands, "Actions");
        ShowCommands();
        Arrange(false);
        return content;
    }

    /// <summary>Shows the commands that can run now.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void ShowCommands() => _buttons.Run(() =>
    {
        _commands.Children.Clear();
        _commands.Children.Add(Build.Action("Refresh", "Read everything again (F5)", Refresh));
        foreach (var id in _profile.Commands)
        {
            if (TitleOf(id) is { } title)
            {
                _commands.Children.Add(Build.Action(title, _context.Shell.Commands.Find(id)!.Tip, () => RunCommand(id)));
            }
        }
    });

    /// <summary>Places the parts in one or two columns.</summary>
    /// <param name="wide">Whether two columns fit.</param>
    private void Arrange(bool wide)
    {
        if (wide == _wide)
        {
            return;
        }

        _wide = wide;
        var columns = wide ? 1 + 1 : 1;
        _grid.ColumnDefinitions = wide ? new("*,*") : new("*");
        _grid.RowDefinitions = [];
        var place = 0;
        foreach (var part in _parts)
        {
            if (part.IsWide && place % columns != 0)
            {
                place++;
            }

            var (row, column) = Math.DivRem(place, columns);
            while (_grid.RowDefinitions.Count <= row)
            {
                _grid.RowDefinitions.Add(new(GridLength.Auto));
            }

            _ = Build.Placed(part, row, column);
            Grid.SetColumnSpan(part, part.IsWide ? columns : 1);
            place += part.IsWide ? columns : 1;
        }
    }
}
