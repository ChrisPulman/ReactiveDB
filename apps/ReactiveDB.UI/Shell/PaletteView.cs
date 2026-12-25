// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>A search box above a list of choices. The keyboard stays in the box while the arrow keys move through the list.</summary>
internal sealed class PaletteView : UserControl, IDisposable
{
    /// <summary>Largest height of the list.</summary>
    private const double ListHeight = 340;

    /// <summary>Shown when no choice matches.</summary>
    private const string NoMatch = "Nothing matches. Try fewer letters.";

    /// <summary>Largest number of listed choices.</summary>
    private const int Limit = 200;

    /// <summary>Rows moved by Page Up and Page Down.</summary>
    private const int PageRows = 10;

    /// <summary>Space above and below a row.</summary>
    private static readonly Avalonia.Thickness RowMargin = new(0, 2);

    /// <summary>Quiet period before slower sources are searched.</summary>
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(150);

    /// <summary>Choices that are known at once.</summary>
    private readonly IReadOnlyList<PaletteEntry> _entries;

    /// <summary>Finds more choices, or null.</summary>
    private readonly Func<string, CancellationToken, Task<IReadOnlyList<PaletteEntry>>>? _more;

    /// <summary>Called with the selected choice.</summary>
    private readonly Action<PaletteEntry> _choose;

    /// <summary>Listed choices.</summary>
    private readonly AvaloniaList<PaletteEntry> _shown = [];

    /// <summary>Search box.</summary>
    private readonly TextBox _search;

    /// <summary>Virtualized list.</summary>
    private readonly ListBox _list = new() { MaxHeight = ListHeight, Focusable = false, BorderThickness = default, Background = Avalonia.Media.Brushes.Transparent };

    /// <summary>Shown when nothing matches.</summary>
    private readonly TextBlock _empty = Build.Text(NoMatch, Palette.Muted);

    /// <summary>Waits until typing pauses.</summary>
    private readonly DispatcherTimer _timer = new() { Interval = SearchDelay };

    /// <summary>Stops a search for more choices.</summary>
    private CancellationTokenSource? _searching;

    /// <summary>Whether the user has asked for the best match before anything was found.</summary>
    private bool _isWanted;

    /// <summary>Initializes a new instance of the <see cref="PaletteView"/> class.</summary>
    /// <param name="placeholder">What can be found.</param>
    /// <param name="entries">Choices that are known at once.</param>
    /// <param name="more">Finds more choices, or null.</param>
    /// <param name="choose">Called with the selected choice.</param>
    private PaletteView(
        string placeholder,
        IReadOnlyList<PaletteEntry> entries,
        Func<string, CancellationToken, Task<IReadOnlyList<PaletteEntry>>>? more,
        Action<PaletteEntry> choose)
    {
        _entries = entries;
        _more = more;
        _choose = choose;
        _search = new() { PlaceholderText = placeholder };
    }

    /// <summary>Gets the listed choices.</summary>
    internal IReadOnlyList<PaletteEntry> Shown => _shown;

    /// <inheritdoc/>
    public void Dispose()
    {
        _timer.Stop();
        _searching?.Cancel();
        _searching?.Dispose();
        _searching = null;
    }

    /// <summary>Creates the view.</summary>
    /// <param name="placeholder">What can be found.</param>
    /// <param name="entries">Choices that are known at once.</param>
    /// <param name="more">Finds more choices, or null.</param>
    /// <param name="choose">Called with the selected choice.</param>
    /// <returns>The view.</returns>
    internal static PaletteView Create(
        string placeholder,
        IReadOnlyList<PaletteEntry> entries,
        Func<string, CancellationToken, Task<IReadOnlyList<PaletteEntry>>>? more,
        Action<PaletteEntry> choose)
    {
        var view = new PaletteView(placeholder, entries, more, choose);
        AutomationProperties.SetName(view._search, placeholder);
        AutomationProperties.SetName(view._list, "Matches");
        view._list.Classes.Add(AppStyles.Dense);
        view._list.ItemsSource = view._shown;
        view._list.ItemTemplate = new FuncDataTemplate<PaletteEntry>(static (entry, _) => entry is null ? new Panel() : CreateRow(entry));
        view._list.Tapped += (_, _) => view.Choose();
        view._search.TextChanged += (_, _) => view.OnTextChanged();
        view._search.AddHandler(KeyDownEvent, view.OnKey, RoutingStrategies.Tunnel);
        view._list.AddHandler(KeyDownEvent, view.OnListKey, RoutingStrategies.Tunnel);
        view._timer.Tick += (_, _) => view.SearchMore();
        view._empty.Margin = new(Build.Gap);
        var layout = new DockPanel { VerticalSpacing = Build.Gap };
        layout.Children.Add(Build.Docked(view._search, Dock.Top));
        layout.Children.Add(Build.Docked(view._empty, Dock.Top));
        layout.Children.Add(view._list);
        view.Content = layout;
        view.Show([]);
        return view;
    }

    /// <summary>Creates a row.</summary>
    /// <param name="entry">Choice.</param>
    /// <returns>The row.</returns>
    private static DockPanel CreateRow(PaletteEntry entry)
    {
        var title = Build.Label(entry.Title, entry.IsReady ? Palette.Text : Palette.Muted);
        var row = new DockPanel { HorizontalSpacing = Build.Gap, Margin = RowMargin };
        row.Children.Add(Build.Docked(Build.Icon(entry.Icon, Palette.Muted), Dock.Left));
        if (entry.Keys.Length != 0)
        {
            row.Children.Add(Build.Docked(Build.Label(entry.Keys, Palette.Muted), Dock.Right));
        }

        var line = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = Build.Gap };
        line.Children.Add(title);
        line.Children.Add(Build.Placed(Build.Label(entry.Detail, Palette.Muted), 0, 1));
        row.Children.Add(line);
        return row;
    }

    /// <summary>Filters at once and searches slower sources after a pause.</summary>
    private void OnTextChanged()
    {
        _isWanted = false;
        _searching?.Cancel();
        Show([]);
        _timer.Stop();
        var searches = _more is not null && !string.IsNullOrWhiteSpace(_search.Text);
        _timer.IsEnabled = searches;
        _empty.Text = searches ? "Searching…" : NoMatch;
    }

    /// <summary>Lists the best matches.</summary>
    /// <param name="found">Choices found by a slower search, which already match.</param>
    private void Show(IReadOnlyList<PaletteEntry> found)
    {
        var text = _search.Text?.Trim() ?? string.Empty;
        var matches = new List<(int Score, int Order, PaletteEntry Entry)>();
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in _entries)
        {
            Add(entry);
        }

        foreach (var entry in found)
        {
            Add(entry);
        }

        matches.Sort(static (left, right) => left.Score == right.Score ? left.Order.CompareTo(right.Order) : right.Score.CompareTo(left.Score));
        _shown.Clear();
        _shown.AddRange(matches.ConvertAll(static match => match.Entry)[..Math.Min(matches.Count, Limit)]);
        _list.SelectedIndex = _shown.Count == 0 ? -1 : 0;
        _empty.IsVisible = _shown.Count == 0;

        void Add(PaletteEntry entry)
        {
            var score = text.Length == 0 ? 0 : entry.Score(text);
            if (score != FuzzyMatch.None && known.Add($"{entry.Title}\n{entry.Detail}"))
            {
                matches.Add((text.Length == 0 && entry.IsReady ? 1 : score + entry.Boost, matches.Count, entry));
            }
        }
    }

    /// <summary>Starts a search for more choices.</summary>
    private void SearchMore()
    {
        _timer.Stop();
        _searching?.Dispose();
        _searching = new();
        _ = SearchAsync(_search.Text?.Trim() ?? string.Empty, _searching.Token);
    }

    /// <summary>Adds the results of a search.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Completion of the search.</returns>
    private async Task SearchAsync(string text, CancellationToken cancellationToken)
    {
        var found = await FindAsync(text, cancellationToken);
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        _empty.Text = NoMatch;
        if (found.Count == 0)
        {
            return;
        }

        // The user can have moved to another choice than the best match already.
        var chosen = _list.SelectedIndex > 0 ? _list.SelectedItem as PaletteEntry : null;
        Show(found);
        if (_isWanted)
        {
            Choose();
            return;
        }

        if (chosen is null || _shown.IndexOf(chosen) is not (var index and >= 0))
        {
            return;
        }

        _list.SelectedIndex = index;
        _list.ScrollIntoView(index);
    }

    /// <summary>Runs a search.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The results. A source that cannot be searched has none, and must not hide the choices that are already listed.</returns>
    private async Task<IReadOnlyList<PaletteEntry>> FindAsync(string text, CancellationToken cancellationToken)
    {
        try
        {
            return await _more!(text, cancellationToken);
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>Reports the selected choice. While nothing is listed, the best match is chosen as soon as the search has found it.</summary>
    private void Choose()
    {
        if (_list.SelectedItem is PaletteEntry entry)
        {
            _choose(entry);
            return;
        }

        _isWanted = true;
        if (_timer.IsEnabled)
        {
            SearchMore();
        }
    }

    /// <summary>Accepts a choice while the keyboard is in the list, which would otherwise only select it again.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Key details.</param>
    private void OnListKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter)
        {
            return;
        }

        e.Handled = true;
        Choose();
    }

    /// <summary>Moves through the list and accepts a choice.</summary>
    /// <param name="sender">Search box.</param>
    /// <param name="e">Key details.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        var offset = e.Key switch
        {
            Key.Down => 1,
            Key.Up => -1,
            Key.PageDown => PageRows,
            Key.PageUp => -PageRows,
            _ => 0,
        };
        if (e.Key is Key.Enter)
        {
            Choose();
        }
        else if (offset == 0)
        {
            return;
        }
        else if (_shown.Count != 0)
        {
            _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + offset, 0, _shown.Count - 1);
        }

        e.Handled = true;
    }
}
