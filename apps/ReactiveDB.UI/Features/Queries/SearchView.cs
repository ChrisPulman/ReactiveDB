// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Features.Queries;

/// <summary>A list with a search on the left and the explanation of the selected entry on the right.</summary>
/// <typeparam name="T">Type of the entries.</typeparam>
internal sealed class SearchView<T> : UserControl, IDisposable
    where T : class
{
    /// <summary>Rating of an entry that does not match.</summary>
    internal const int NoMatch = 4;

    /// <summary>Largest height of the lists.</summary>
    private const double LargestHeight = 330;

    /// <summary>Smallest height of the lists.</summary>
    private const double SmallestHeight = 170;

    /// <summary>Parts of the window that the title and buttons of a dialog need.</summary>
    private const double Surroundings = 230;

    /// <summary>Space around the explanation.</summary>
    private static readonly Thickness Inset = new(12, 0, 0, 0);

    /// <summary>Texts of the view.</summary>
    private readonly SearchTexts _texts;

    /// <summary>Rates how an entry matches a text. Zero is the best.</summary>
    private readonly Func<T, string, int> _rate;

    /// <summary>Creates the explanation of an entry.</summary>
    private readonly Func<T, IReadOnlyList<Control>> _explain;

    /// <summary>Searched text.</summary>
    private readonly TextBox _search;

    /// <summary>Found entries.</summary>
    private readonly ListBox _list = Build.Paint(new ListBox(), BackgroundProperty, Palette.Surface);

    /// <summary>Number of found entries.</summary>
    private readonly TextBlock _count = Build.Label(string.Empty, Palette.Muted);

    /// <summary>Explanation of the selected entry.</summary>
    private readonly StackPanel _details = new() { Spacing = Build.Gap, Margin = Inset };

    /// <summary>Every entry.</summary>
    private IReadOnlyList<T> _items = [];

    /// <summary>Initializes a new instance of the <see cref="SearchView{T}"/> class.</summary>
    /// <param name="texts">Texts of the view.</param>
    /// <param name="rate">Rates how an entry matches a text, from zero for the best match to <see cref="NoMatch"/>.</param>
    /// <param name="explain">Creates the explanation of an entry.</param>
    private SearchView(SearchTexts texts, Func<T, string, int> rate, Func<T, IReadOnlyList<Control>> explain)
    {
        _texts = texts;
        _rate = rate;
        _explain = explain;
        _search = new() { PlaceholderText = texts.Hint };
    }

    /// <summary>Gets the selected entry, or null.</summary>
    internal T? Selected => _list.SelectedItem as T;

    /// <summary>Gets a signal that tells whether an entry is selected.</summary>
    internal StateSignal<bool> IsSelected { get; } = new(false);

    /// <summary>Gets or sets the action that follows another selection.</summary>
    internal Action? Changed { get; set; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => IsSelected.Dispose();

    /// <summary>Creates the view.</summary>
    /// <param name="texts">Texts of the view.</param>
    /// <param name="rate">Rates how an entry matches a text, from zero for the best match to <see cref="NoMatch"/>.</param>
    /// <param name="row">Creates the line of an entry.</param>
    /// <param name="explain">Creates the explanation of an entry.</param>
    /// <returns>The view without entries.</returns>
    internal static SearchView<T> Create(SearchTexts texts, Func<T, string, int> rate, Func<T, Control> row, Func<T, IReadOnlyList<Control>> explain)
    {
        const int rows = 2;
        var view = new SearchView<T>(texts, rate, explain);
        AutomationProperties.SetName(view._search, texts.Search);
        AutomationProperties.SetName(view._list, texts.List);
        AutomationProperties.SetLiveSetting(view._count, AutomationLiveSetting.Polite);
        view._list.ItemTemplate = new FuncDataTemplate<T>((item, _) => item is null ? new Panel() : row(item));
        view._list.SelectionChanged += (_, _) => view.Explain();
        view._search.TextChanged += (_, _) => view.Search(0);
        view._search.KeyDown += (_, e) => view.OnSearchKey(e);
        var scroll = new ScrollViewer { Content = view._details };
        var layout = new Grid { ColumnDefinitions = new("2*,3*"), RowDefinitions = new("Auto,*,Auto"), RowSpacing = Build.Gap, Height = LargestHeight };
        Grid.SetRowSpan(scroll, rows);
        layout.Children.AddRange([Build.Placed(view._search, 0, 0), Build.Placed(view._list, 1, 0), Build.Placed(view._count, rows, 0), Build.Placed(scroll, 0, 1)]);
        view.Content = layout;
        return view;
    }

    /// <summary>Changes the entries and keeps the selected place.</summary>
    /// <param name="items">Entries, the most important one first.</param>
    /// <param name="text">New searched text, or null to keep it.</param>
    internal void Show(IReadOnlyList<T> items, string? text = null)
    {
        var place = Math.Max(0, _list.SelectedIndex);
        _items = items;
        _search.Text = text ?? _search.Text;
        Search(place);
    }

    /// <summary>Moves the keyboard to the search.</summary>
    internal void FocusSearch()
    {
        _ = _search.Focus();
        _search.SelectAll();
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        // A list of a fixed height would push the buttons of the dialog out of a low window.
        if (Content is Grid layout && TopLevel.GetTopLevel(this) is { } window)
        {
            layout.Height = Math.Clamp(window.ClientSize.Height - Surroundings, SmallestHeight, LargestHeight);
        }

        return base.MeasureOverride(availableSize);
    }

    /// <summary>Shows the entries that match the searched text, the best one first.</summary>
    /// <param name="place">Entry to select.</param>
    private void Search(int place)
    {
        var text = _search.Text?.Trim() ?? string.Empty;
        var found = new List<T>();
        for (var rating = 0; rating < NoMatch; rating++)
        {
            foreach (var item in _items)
            {
                if (_rate(item, text) == rating)
                {
                    found.Add(item);
                }
            }
        }

        _list.ItemsSource = found;
        _list.SelectedIndex = Math.Min(place, found.Count - 1);
        _count.Text = StatusText.Count(found.Count, _texts.Unit);
        Explain();
    }

    /// <summary>Moves through the list while the keyboard stays in the search.</summary>
    /// <param name="e">Key details.</param>
    private void OnSearchKey(KeyEventArgs e)
    {
        var step = e.Key switch
        {
            Key.Down => 1,
            Key.Up => -1,
            _ => 0,
        };
        if (step == 0 || _list.ItemCount == 0)
        {
            return;
        }

        _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + step, 0, _list.ItemCount - 1);
        _list.ScrollIntoView(_list.SelectedIndex);
        e.Handled = true;
    }

    /// <summary>Explains the selected entry.</summary>
    private void Explain()
    {
        IsSelected.Value = Selected is not null;
        Changed?.Invoke();
        _details.Children.Clear();
        if (Selected is { } selected)
        {
            _details.Children.AddRange(_explain(selected));
        }
        else
        {
            _details.Children.Add(Build.Text(_texts.Missing, Palette.Muted));
        }
    }
}
