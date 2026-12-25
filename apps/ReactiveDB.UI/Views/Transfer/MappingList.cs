// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Views.Transfer;

/// <summary>Shows where every source column goes: whether it is imported, its name, its type and whether it is a key.</summary>
internal sealed class MappingList : UserControl
{
    /// <summary>Height of the list.</summary>
    private const double ListHeight = 230;

    /// <summary>Space for the scroll bar beside the rows.</summary>
    private const double ScrollSpace = 14;

    /// <summary>Position of the type.</summary>
    private const int TypeColumn = 2;

    /// <summary>Position of the key.</summary>
    private const int KeyColumn = 3;

    /// <summary>Text for a source column without a destination.</summary>
    private const string LeftOut = "(leave out)";

    /// <summary>Widths of the source, name, type and key.</summary>
    private const string Widths = "*,1.05*,1.1*,40";

    /// <summary>Source columns.</summary>
    private readonly AvaloniaList<MappingEntry> _entries = [];

    /// <summary>Entries by the existing table, the name in the source and its number among equal names. They keep what the user changed while the same source is read in another way.</summary>
    private readonly Dictionary<(CatalogItem? Table, string Source, int Number), MappingEntry> _earlier = [];

    /// <summary>Visible rows.</summary>
    private readonly ItemsControl _list = new() { ItemsPanel = new FuncTemplate<Panel?>(static () => new VirtualizingStackPanel()) };

    /// <summary>Area of the rows. It can have the keyboard, but the Tab key passes it.</summary>
    private readonly ScrollViewer _area = new() { Height = ListHeight, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = true };

    /// <summary>Reports changes.</summary>
    private readonly Action _changed;

    /// <summary>Destination columns, or null for a new table.</summary>
    private TableModel? _table;

    /// <summary>Offered destinations.</summary>
    private string[] _targets = [];

    /// <summary>Offered types of a new table.</summary>
    private IReadOnlyList<string> _types = [];

    /// <summary>What identifies the source of the rows, or null.</summary>
    private object? _source;

    /// <summary>Whether a changed state is being shown, so that the controls do not report it as a change of the user.</summary>
    private bool _isShowing;

    /// <summary>Initializes a new instance of the <see cref="MappingList"/> class.</summary>
    /// <param name="changed">Reports changes.</param>
    private MappingList(Action changed) => _changed = changed;

    /// <summary>Gets the current destinations.</summary>
    internal IReadOnlyList<ImportColumn> Columns => Array.ConvertAll([.. _entries], static entry => entry.Column);

    /// <summary>Creates the list.</summary>
    /// <param name="changed">Reports changes.</param>
    /// <returns>The list.</returns>
    internal static MappingList Create(Action changed)
    {
        var view = new MappingList(changed);
        view._list.ItemsSource = view._entries;
        view._list.ItemTemplate = new FuncDataTemplate<MappingEntry>((entry, _) => entry is null ? new Panel() : view.CreateRow(entry));
        AutomationProperties.SetName(view._list, "Columns");
        var header = new Grid { ColumnDefinitions = new(Widths), ColumnSpacing = Build.Gap, Margin = new(Build.Gap, 0, ScrollSpace, 0) };
        header.Children.AddRange(
        [
            Build.Label("From", Palette.Muted),
            Build.Placed(Build.Label("To", Palette.Muted), 0, 1),
            Build.Placed(Build.Label("Type", Palette.Muted), 0, TypeColumn),
            Build.Placed(Build.Label("Key", Palette.Muted), 0, KeyColumn),
        ]);
        view._area.Content = view._list;
        Avalonia.Input.KeyboardNavigation.SetIsTabStop(view._area, false);
        AutomationProperties.SetName(view._area, "Columns");
        var border = new Border { BorderThickness = new(1), Child = view._area };
        _ = Build.Paint(border, Border.BorderBrushProperty, Palette.Border);
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange(
        [
            header,
            border,
            Build.Row(Build.Action("All", "Import every column", () => view.IncludeAll(true)), Build.Action("None", "Import no column", () => view.IncludeAll(false))),
        ]);
        view.Content = layout;
        return view;
    }

    /// <summary>Removes the rows. What the user changed is used again when the same source can be read. What the user is typing reaches no other field.</summary>
    internal void Clear()
    {
        var hadKeyboard = FocusFinder.IsWithin(_list);
        Remember();
        _entries.Clear();
        if (hadKeyboard)
        {
            _ = _area.Focus();
        }
    }

    /// <summary>Tells whether the rows belong to a source.</summary>
    /// <param name="source">What identifies the source.</param>
    /// <returns>Whether its columns are shown.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Shows(object? source) => _entries.Count != 0 && Equals(source, _source);

    /// <summary>Shows the destinations. What the user changed stays when the same source was read in another way, and so do the keyboard and a text that is being typed.</summary>
    /// <param name="columns">Suggested destinations.</param>
    /// <param name="rows">Source, whose first row gives the examples.</param>
    /// <param name="table">Existing destination, or null for a new table.</param>
    /// <param name="types">Types offered for a new table.</param>
    /// <param name="source">What identifies the source, or null when there is only one.</param>
    internal void Show(IReadOnlyList<ImportColumn> columns, RawRows rows, TableModel? table, IReadOnlyList<string> types, object? source)
    {
        Remember();
        if (!Equals(source, _source))
        {
            _earlier.Clear();
            _source = source;
        }

        var entries = CreateEntries(columns, rows, table, types);
        if (!Use(table, types) || !HasSameColumns(entries))
        {
            Replace(entries);
            return;
        }

        for (var index = 0; index < entries.Count; index++)
        {
            _entries[index].Take(entries[index]);
            Show(_entries[index]);
        }
    }

    /// <summary>Counts the columns with the same name.</summary>
    /// <param name="numbers">Number of columns by name.</param>
    /// <param name="source">Name.</param>
    /// <returns>Number of earlier columns with the name.</returns>
    private static int NumberOf(Dictionary<string, int> numbers, string source)
    {
        var number = numbers.GetValueOrDefault(source);
        numbers[source] = number + 1;
        return number;
    }

    /// <summary>Creates the type of an existing column, which follows the choice of the column.</summary>
    /// <param name="entry">Column.</param>
    /// <returns>Text.</returns>
    private static TextBlock CreateKnownType(MappingEntry entry)
    {
        var label = Build.Label(entry.Column.Type, Palette.Muted);
        label.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        entry.Shown += () => label.Text = entry.Column.Type;
        return label;
    }

    /// <summary>Creates the entries with what the user changed before.</summary>
    /// <param name="columns">Suggested destinations.</param>
    /// <param name="rows">Source, whose first row gives the examples.</param>
    /// <param name="table">Existing destination, or null for a new table.</param>
    /// <param name="types">Types offered for a new table.</param>
    /// <returns>The entries.</returns>
    private List<MappingEntry> CreateEntries(IReadOnlyList<ImportColumn> columns, RawRows rows, TableModel? table, IReadOnlyList<string> types)
    {
        var first = rows.Sample is [var row, ..] ? row.Values : [];
        var entries = new List<MappingEntry>(columns.Count);
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var column in columns)
        {
            var example = column.Position < first.Length ? CellText.Preview(first[column.Position]) : string.Empty;
            var isKnown = _earlier.TryGetValue((table?.Item, column.Source, NumberOf(numbers, column.Source)), out var earlier);
            entries.Add(new(column, example, types) { Column = isKnown ? earlier!.Carry(column, table, types) : column });
        }

        return entries;
    }

    /// <summary>Uses the names and types of a destination for the choices of the rows.</summary>
    /// <param name="table">Existing destination, or null for a new table.</param>
    /// <param name="types">Types offered for a new table.</param>
    /// <returns>Whether the choices are the same as before, so that their controls can stay.</returns>
    private bool Use(TableModel? table, IReadOnlyList<string> types)
    {
        string[] targets = table is null ? [] : [LeftOut, .. ImportMapping.Writable(table).ConvertAll(static column => column.Name)];
        var isSame = (table is null) == (_table is null) && targets.AsSpan().SequenceEqual(_targets) && types.SequenceEqual(_types);
        (_table, _types, _targets) = (table, types, targets);
        return isSame;
    }

    /// <summary>Tells whether the shown rows belong to the same columns of the source.</summary>
    /// <param name="entries">New entries.</param>
    /// <returns>Whether every name is the same.</returns>
    private bool HasSameColumns(List<MappingEntry> entries)
    {
        if (entries.Count != _entries.Count)
        {
            return false;
        }

        for (var index = 0; index < entries.Count; index++)
        {
            if (entries[index].Source != _entries[index].Source)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Remembers the entries, because other ones can take their place.</summary>
    private void Remember()
    {
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in _entries)
        {
            _earlier[(_table?.Item, entry.Source, NumberOf(numbers, entry.Source))] = entry;
        }
    }

    /// <summary>Shows other entries. The keyboard stays at the same control of the same column. When the column is gone, no other one receives what the user is typing.</summary>
    /// <param name="entries">Entries.</param>
    private void Replace(List<MappingEntry> entries)
    {
        var place = NamedPlace.Of(_list);
        var source = (FocusFinder.Current(_list)?.DataContext as MappingEntry)?.Source;
        _entries.Clear();
        _entries.AddRange(entries);
        if (place is null)
        {
            return;
        }

        var index = entries.FindIndex(entry => entry.Source == source);
        if (index >= 0)
        {
            UpdateLayout();
            _list.ScrollIntoView(index);
            UpdateLayout();
            _ = place.Return();
        }
        else
        {
            _ = _area.Focus();
        }
    }

    /// <summary>Shows the current state of an entry in its controls.</summary>
    /// <param name="entry">Column.</param>
    private void Show(MappingEntry entry)
    {
        _isShowing = true;
        entry.Shown?.Invoke();
        _isShowing = false;
    }

    /// <summary>Creates the controls of a column.</summary>
    /// <param name="entry">Column.</param>
    /// <returns>Row.</returns>
    private Grid CreateRow(MappingEntry entry)
    {
        var name = new TextBlock { Text = entry.Source, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        var check = new CheckBox { Content = name, IsChecked = entry.Column.IsIncluded, MinWidth = 0, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        AutomationProperties.SetName(check, $"Import {entry.Source}");
        var key = new CheckBox { IsChecked = entry.Column.IsKey, MinWidth = 0, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
        AutomationProperties.SetName(key, $"{entry.Source} is a key");
        ToolTip.SetTip(key, "The key identifies a row");
        check.IsCheckedChanged += (_, _) => Change(entry, entry.Column with { IsIncluded = check.IsChecked is true });
        key.IsCheckedChanged += (_, _) => Change(entry, entry.Column.WithKey(key.IsChecked is true));
        entry.Shown = () =>
        {
            check.IsChecked = entry.Column.IsIncluded;
            key.IsChecked = entry.Column.IsKey;
            ToolTip.SetTip(check, entry.Example.Length == 0 ? entry.Source : $"{entry.Source}, for example {entry.Example}");
        };
        var row = new Grid { ColumnDefinitions = new(Widths), ColumnSpacing = Build.Gap, Margin = new(Build.Gap, 1, ScrollSpace, 1) };
        row.Children.AddRange(
        [
            check,
            Build.Placed<Control>(_table is null ? CreateName(entry) : CreateTarget(entry), 0, 1),
            Build.Placed<Control>(_table is null ? CreateType(entry) : CreateKnownType(entry), 0, TypeColumn),
            Build.Placed(key, 0, KeyColumn),
        ]);
        Show(entry);
        return row;
    }

    /// <summary>Creates the name of a new column.</summary>
    /// <param name="entry">Column.</param>
    /// <returns>Input.</returns>
    private TextBox CreateName(MappingEntry entry)
    {
        var box = new TextBox { Text = entry.Column.Name, MinWidth = 0 };
        AutomationProperties.SetName(box, $"Name for {entry.Source}");
        box.PropertyChanged += (_, e) =>
        {
            // The event about changed text comes a moment later, and rows that arrive in between would take the last letter away.
            if (e.Property == TextBox.TextProperty)
            {
                Change(entry, entry.Column with { Name = box.Text?.Trim() ?? string.Empty });
            }
        };
        entry.Shown += () =>
        {
            if ((box.Text?.Trim() ?? string.Empty) != entry.Column.Name)
            {
                box.Text = entry.Column.Name;
            }
        };
        return box;
    }

    /// <summary>Creates the choice between the columns of an existing table.</summary>
    /// <param name="entry">Column.</param>
    /// <returns>Input.</returns>
    private ComboBox CreateTarget(MappingEntry entry)
    {
        var box = new ComboBox { ItemsSource = _targets, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, MinWidth = 0 };
        AutomationProperties.SetName(box, $"Column for {entry.Source}");
        box.SelectionChanged += (_, _) =>
        {
            var target = box.SelectedIndex > 0 ? _targets[box.SelectedIndex] : string.Empty;
            Change(entry, entry.Column with { Name = target, Type = _table?.Column(target)?.Type ?? string.Empty, IsIncluded = target.Length != 0 });
        };
        entry.Shown += () => box.SelectedIndex = Math.Max(0, Array.IndexOf(_targets, entry.Column.Name));
        return box;
    }

    /// <summary>Creates the type of a new column.</summary>
    /// <param name="entry">Column.</param>
    /// <returns>Input.</returns>
    private ComboBox CreateType(MappingEntry entry)
    {
        var box = new ComboBox { IsEditable = true, ItemsSource = _types, Text = entry.Column.Type, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, MinWidth = 0 };
        AutomationProperties.SetName(box, $"Type of {entry.Source}");
        box.PropertyChanged += (_, e) =>
        {
            if (e.Property == ComboBox.TextProperty)
            {
                Change(entry, entry.Column with { Type = box.Text?.Trim() ?? string.Empty });
            }
        };
        entry.Shown += () =>
        {
            if ((box.Text?.Trim() ?? string.Empty) != entry.Column.Type)
            {
                box.Text = entry.Column.Type;
            }
        };
        return OpenListKeys.Add(box);
    }

    /// <summary>Remembers a change by the user. Another control of the row can follow it, for example the type after the key.</summary>
    /// <param name="entry">Column.</param>
    /// <param name="column">New state.</param>
    private void Change(MappingEntry entry, ImportColumn column)
    {
        if (_isShowing || entry.Column == column)
        {
            return;
        }

        entry.Column = column;
        Show(entry);
        _changed();
    }

    /// <summary>Selects or clears every column.</summary>
    /// <param name="included">Whether the columns are imported.</param>
    private void IncludeAll(bool included)
    {
        foreach (var entry in _entries)
        {
            entry.Column = entry.Column with { IsIncluded = included && (_table is null || entry.Column.Name.Length != 0) };
            Show(entry);
        }

        _changed();
    }
}
