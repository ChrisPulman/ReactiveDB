// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data.Hub;

namespace ReactiveDB.UI.Views.Sources;

/// <summary>Selects tables from every open source and gives them names for queries.</summary>
internal sealed class CombineView : UserControl
{
    /// <summary>Height of the list.</summary>
    private const double ListHeight = 280;

    /// <summary>Every source followed by its tables.</summary>
    private readonly List<CombineEntry> _entries = [];

    /// <summary>Entries that match the search.</summary>
    private readonly AvaloniaList<CombineEntry> _shown = [];

    /// <summary>Search box.</summary>
    private readonly TextBox _search = new() { PlaceholderText = "Find a table" };

    /// <summary>Virtualized list.</summary>
    private readonly ListBox _list = new() { Height = ListHeight, BorderThickness = new(1) };

    /// <summary>Name of the current table in queries.</summary>
    private readonly TextBox _name = new() { IsEnabled = false };

    /// <summary>Tells what is selected, or what is wrong.</summary>
    private readonly TextBlock _summary = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Names that no selected table can have.</summary>
    private readonly IReadOnlyCollection<string> _taken;

    /// <summary>Whether the list is being filled again.</summary>
    private bool _isFiltering;

    /// <summary>Initializes a new instance of the <see cref="CombineView"/> class.</summary>
    /// <param name="taken">Names that no selected table can have.</param>
    private CombineView(IReadOnlyCollection<string> taken) => _taken = taken;

    /// <summary>Gets the listed entries.</summary>
    internal IReadOnlyList<CombineEntry> Shown => _shown;

    /// <summary>Gets the selected tables in the order of the list.</summary>
    internal IReadOnlyList<HubChoice> Choices
    {
        get
        {
            var choices = new List<HubChoice>();
            foreach (var entry in _entries)
            {
                if (entry is { IsSelected: true, Item: { } item })
                {
                    choices.Add(new(entry.Source, item, entry.Name));
                }
            }

            return choices;
        }
    }

    /// <summary>Creates the view.</summary>
    /// <param name="taken">Names that no selected table can have, because the combined source has tables of its own.</param>
    /// <returns>The view.</returns>
    internal static CombineView Create(IReadOnlyCollection<string> taken)
    {
        var view = new CombineView(taken);
        AutomationProperties.SetName(view._search, "Find a table");
        AutomationProperties.SetName(view._list, "Tables of the open sources");
        AutomationProperties.SetLiveSetting(view._summary, AutomationLiveSetting.Polite);
        _ = Build.Paint(view._list, BorderBrushProperty, Palette.Border);
        view._list.Classes.Add(AppStyles.Dense);
        view._list.ItemsSource = view._shown;
        view._list.ItemTemplate = new FuncDataTemplate<CombineEntry>(static (entry, _) => entry is null ? new Panel() : CombineRow.Create(entry));
        view._list.ContainerPrepared += (_, e) => AutomationProperties.SetName(e.Container, (e.Container.DataContext as CombineEntry ?? view._shown[e.Index]).Accessible);
        view._list.SelectionChanged += (_, _) => view.OnSelected();
        view._list.Tapped += (_, _) => view.Toggle();
        view._list.AddHandler(KeyDownEvent, view.OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        ListKeys.PassEnter(view._list, view);
        view._search.TextChanged += (_, _) => view.Filter();
        view._name.TextChanged += (_, _) => view.OnNamed();
        var layout = new StackPanel { Spacing = Build.Gap + Build.Gap };
        layout.Children.AddRange([
            Build.Text("Select the tables that you want to use in the same query. Their rows stay where they are and are read when a query needs them."),
            view._search,
            view._list,
            Build.Field("Name in queries", view._name),
            view._summary,
        ]);
        view.Content = layout;
        view.Summarize();
        return view;
    }

    /// <summary>Moves the keyboard to the search box.</summary>
    internal void Start() => _ = _search.Focus(NavigationMethod.Tab);

    /// <summary>Adds a source whose tables are not known yet.</summary>
    /// <param name="entry">Entry of the source.</param>
    /// <param name="selected">Tables that are selected already. Those of the source are listed until all of its tables are known.</param>
    internal void AddSource(CombineEntry entry, IReadOnlyList<HubChoice> selected)
    {
        _entries.Add(entry);
        foreach (var choice in selected)
        {
            if (ReferenceEquals(choice.Source, entry.Source))
            {
                _entries.Add(new(choice.Source, choice.Item) { IsSelected = true, Name = choice.Name });
            }
        }

        Filter();
        Summarize();
    }

    /// <summary>Adds the tables of a source. Selected tables that are not among them stay selected.</summary>
    /// <param name="source">Entry of the source.</param>
    /// <param name="tables">Its tables.</param>
    /// <param name="missing">Remark about selected tables that are not among them.</param>
    internal void AddTables(CombineEntry source, IReadOnlyList<CombineEntry> tables, string missing)
    {
        var others = _entries.FindAll(entry => entry.Item is not null && ReferenceEquals(entry.Source, source.Source));
        _ = _entries.RemoveAll(others.Contains);
        var all = new List<CombineEntry>(tables.Count + others.Count);
        foreach (var table in tables)
        {
            // An entry that is listed already keeps its state and the keyboard.
            var choice = new HubChoice(table.Source, table.Item!, string.Empty);
            var known = others.Find(entry => choice.IsSameTable(new(entry.Source, entry.Item!, string.Empty)));
            all.Add(known ?? table);
            _ = known is not null && others.Remove(known);
        }

        foreach (var entry in others)
        {
            entry.Remark = missing;
        }

        all.AddRange(others);
        _entries.InsertRange(_entries.IndexOf(source) + 1, all);
        Filter();
        Summarize();
    }

    /// <summary>Checks the selection and shows the first problem.</summary>
    /// <returns>Whether the selection can be used.</returns>
    internal bool Validate()
    {
        var used = new HashSet<string>(_taken, StringComparer.OrdinalIgnoreCase);
        var count = 0;
        foreach (var entry in _entries)
        {
            if (!entry.IsSelected)
            {
                continue;
            }

            count++;
            if ((HubNames.Problem(entry.Name) ?? (used.Add(entry.Name) ? null : $"Another table is already named {entry.Name}. Choose another name.")) is not { } problem)
            {
                continue;
            }

            Reveal(entry, problem);
            return false;
        }

        if (count == 0)
        {
            Warn("Select at least one table.");
        }

        return count != 0;
    }

    /// <summary>Shows a table whose name must change.</summary>
    /// <param name="entry">Table.</param>
    /// <param name="problem">Problem with its name.</param>
    private void Reveal(CombineEntry entry, string problem)
    {
        _search.Text = string.Empty;
        Filter();
        _list.SelectedItem = entry;
        _list.ScrollIntoView(entry);
        Warn(problem);
        _ = _name.Focus(NavigationMethod.Tab);
        _name.SelectAll();
    }

    /// <summary>Shows a problem below the list.</summary>
    /// <param name="problem">Problem.</param>
    private void Warn(string problem)
    {
        _summary.Text = problem;
        _ = Build.Paint(_summary, TextBlock.ForegroundProperty, Palette.Danger);
        _summary.BringIntoView();
    }

    /// <summary>Lists the entries that match the search, with the sources that they belong to.</summary>
    private void Filter()
    {
        var text = _search.Text?.Trim() ?? string.Empty;
        var current = _list.SelectedItem;
        var focused = FocusedEntry();

        // The name that is being typed may no longer contain the text by which its table was found.
        var shown = text.Length == 0 ? _entries : Matching(text, _name.IsKeyboardFocusWithin ? current : null);
        _isFiltering = true;
        _shown.Clear();
        _shown.AddRange(shown);
        _list.SelectedItem = current;
        _isFiltering = false;
        OnSelected();
        if (focused is not null)
        {
            FocusRow(focused);
        }
    }

    /// <summary>Lists the tables that contain a text. Their source is listed once above its first match.</summary>
    /// <param name="text">Text.</param>
    /// <param name="kept">Entry that is listed in any case, or null.</param>
    /// <returns>Sources and tables.</returns>
    private List<CombineEntry> Matching(string text, object? kept)
    {
        var shown = new List<CombineEntry>(_entries.Count);
        CombineEntry? source = null;
        foreach (var entry in _entries)
        {
            if (entry.Item is null)
            {
                source = entry;
                continue;
            }

            if (!entry.Matches(text) && !ReferenceEquals(entry, kept))
            {
                continue;
            }

            if (source is not null)
            {
                shown.Add(source);
                source = null;
            }

            shown.Add(entry);
        }

        return shown;
    }

    /// <summary>Gets the entry whose row has the keyboard. It is not always selected, because the Tab key only moves into the list.</summary>
    /// <returns>The entry, or null when the keyboard is somewhere else.</returns>
    private CombineEntry? FocusedEntry() =>
        FocusFinder.Current(_list)?.FindAncestorOfType<ListBoxItem>(true) is { } row && _list.IsVisualAncestorOf(row) ? _list.ItemFromContainer(row) as CombineEntry : null;

    /// <summary>Moves the keyboard to a row, which was created again.</summary>
    /// <param name="entry">Entry of the row. When it is no longer listed, the search box gets the keyboard.</param>
    private void FocusRow(CombineEntry entry)
    {
        _list.ScrollIntoView(entry);
        UpdateLayout();
        _ = (_list.ContainerFromItem(entry) ?? _search).Focus(NavigationMethod.Tab);
    }

    /// <summary>Selects or releases the current table.</summary>
    private void Toggle()
    {
        if (_list.SelectedItem is not CombineEntry { Item: { } item } entry)
        {
            return;
        }

        entry.IsSelected = !entry.IsSelected;
        if (entry is { IsSelected: true, Name.Length: 0 })
        {
            var used = new HashSet<string>(_taken, StringComparer.OrdinalIgnoreCase);
            foreach (var other in _entries)
            {
                _ = other.IsSelected && used.Add(other.Name);
            }

            entry.Name = HubNames.Suggest(entry.Source, item, used);
        }

        Refresh(entry);
        OnSelected();
        Summarize();
    }

    /// <summary>Updates the visible row of an entry.</summary>
    /// <param name="entry">Entry.</param>
    private void Refresh(CombineEntry entry)
    {
        if (_list.ContainerFromItem(entry) is not { } container)
        {
            return;
        }

        AutomationProperties.SetName(container, entry.Accessible);
        container.FindDescendantOfType<CombineRow>()?.Refresh();
    }

    /// <summary>Offers the name of the current table.</summary>
    private void OnSelected()
    {
        // The list is empty for a moment while it is filled again. The input would lose the keyboard if it were disabled then.
        if (_isFiltering)
        {
            return;
        }

        var entry = _list.SelectedItem as CombineEntry;
        _name.Text = entry is { IsSelected: true } ? entry.Name : string.Empty;
        _name.IsEnabled = entry is { IsSelected: true };
    }

    /// <summary>Stores a name that the user typed.</summary>
    private void OnNamed()
    {
        // The box also reports the names that this view writes into it.
        var name = _name.Text?.Trim() ?? string.Empty;
        if (_list.SelectedItem is not CombineEntry { IsSelected: true } entry || entry.Name == name)
        {
            return;
        }

        entry.Name = name;
        Refresh(entry);
        Summarize();
    }

    /// <summary>Tells how many tables are selected.</summary>
    private void Summarize()
    {
        var sources = new HashSet<object>();
        var tables = 0;
        foreach (var entry in _entries)
        {
            if (!entry.IsSelected)
            {
                continue;
            }

            tables++;
            _ = sources.Add(entry.Source);
        }

        _summary.Text = tables == 0
            ? "No table is selected. Press Space or click to select one."
            : $"{(tables == 1 ? "1 table" : $"{tables:N0} tables")} from {(sources.Count == 1 ? "1 source" : $"{sources.Count:N0} sources")} selected.";
        _ = Build.Paint(_summary, TextBlock.ForegroundProperty, Palette.Muted);
    }

    /// <summary>Selects tables with the keyboard.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Key.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Space)
        {
            return;
        }

        Toggle();
        e.Handled = true;
    }
}
