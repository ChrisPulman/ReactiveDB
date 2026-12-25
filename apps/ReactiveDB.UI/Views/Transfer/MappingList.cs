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

    /// <summary>Visible rows.</summary>
    private readonly ItemsControl _list = new() { ItemsPanel = new FuncTemplate<Panel?>(static () => new VirtualizingStackPanel()) };

    /// <summary>Reports changes.</summary>
    private readonly Action _changed;

    /// <summary>Destination columns, or null for a new table.</summary>
    private TableModel? _table;

    /// <summary>Offered destinations.</summary>
    private string[] _targets = [];

    /// <summary>Offered types of a new table.</summary>
    private IReadOnlyList<string> _types = [];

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
        var scroll = new ScrollViewer { Content = view._list, Height = ListHeight, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var border = new Border { BorderThickness = new(1), Child = scroll };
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

    /// <summary>Removes the rows.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Clear() => _entries.Clear();

    /// <summary>Replaces the rows.</summary>
    /// <param name="columns">Destinations.</param>
    /// <param name="rows">Source, whose first row gives the examples.</param>
    /// <param name="table">Existing destination, or null for a new table.</param>
    /// <param name="types">Types offered for a new table.</param>
    internal void Show(IReadOnlyList<ImportColumn> columns, RawRows rows, TableModel? table, IReadOnlyList<string> types)
    {
        _table = table;
        _types = types;
        _targets = table is null ? [] : [LeftOut, .. ImportMapping.Writable(table).ConvertAll(static column => column.Name)];
        var first = rows.Sample is [var row, ..] ? row.Values : [];
        var entries = new List<MappingEntry>(columns.Count);
        foreach (var column in columns)
        {
            entries.Add(new(column, column.Position < first.Length ? CellText.Preview(first[column.Position]) : string.Empty));
        }

        _entries.Clear();
        _entries.AddRange(entries);
    }

    /// <summary>Creates the type of an existing column, which follows the choice of the column.</summary>
    /// <param name="entry">Column.</param>
    /// <returns>Text.</returns>
    private static TextBlock CreateKnownType(MappingEntry entry)
    {
        var label = Build.Label(entry.Column.Type, Palette.Muted);
        label.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        return label;
    }

    /// <summary>Creates the controls of a column.</summary>
    /// <param name="entry">Column.</param>
    /// <returns>Row.</returns>
    private Grid CreateRow(MappingEntry entry)
    {
        var name = new TextBlock { Text = entry.Source, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap };
        var check = new CheckBox { Content = name, IsChecked = entry.Column.IsIncluded, MinWidth = 0, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        AutomationProperties.SetName(check, $"Import {entry.Source}");
        ToolTip.SetTip(check, entry.Example.Length == 0 ? entry.Source : $"{entry.Source}, for example {entry.Example}");
        var key = new CheckBox { IsChecked = entry.Column.IsKey, MinWidth = 0, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
        AutomationProperties.SetName(key, $"{entry.Source} is a key");
        ToolTip.SetTip(key, "The key identifies a row");
        check.IsCheckedChanged += (_, _) => Change(entry, entry.Column with { IsIncluded = check.IsChecked is true });
        var known = CreateKnownType(entry);
        var type = _table is null ? CreateType(entry) : null;
        key.IsCheckedChanged += (_, _) =>
        {
            Change(entry, entry.Column.WithKey(key.IsChecked is true));
            type?.Text = entry.Column.Type;
        };
        var row = new Grid { ColumnDefinitions = new(Widths), ColumnSpacing = Build.Gap, Margin = new(Build.Gap, 1, ScrollSpace, 1) };
        row.Children.AddRange(
        [
            check,
            Build.Placed<Control>(_table is null ? CreateName(entry) : CreateTarget(entry, check, known), 0, 1),
            Build.Placed<Control>(type is null ? known : type, 0, TypeColumn),
            Build.Placed(key, 0, KeyColumn),
        ]);
        return row;
    }

    /// <summary>Creates the name of a new column.</summary>
    /// <param name="entry">Column.</param>
    /// <returns>Input.</returns>
    private TextBox CreateName(MappingEntry entry)
    {
        var box = new TextBox { Text = entry.Column.Name, MinWidth = 0 };
        AutomationProperties.SetName(box, $"Name for {entry.Source}");
        box.TextChanged += (_, _) => Change(entry, entry.Column with { Name = box.Text?.Trim() ?? string.Empty });
        return box;
    }

    /// <summary>Creates the choice between the columns of an existing table.</summary>
    /// <param name="entry">Column.</param>
    /// <param name="check">Follows the choice.</param>
    /// <param name="known">Shows the type of the chosen column.</param>
    /// <returns>Input.</returns>
    private ComboBox CreateTarget(MappingEntry entry, CheckBox check, TextBlock known)
    {
        var box = new ComboBox
        {
            ItemsSource = _targets,
            SelectedIndex = Math.Max(0, Array.IndexOf(_targets, entry.Column.Name)),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            MinWidth = 0,
        };
        AutomationProperties.SetName(box, $"Column for {entry.Source}");
        box.SelectionChanged += (_, _) =>
        {
            var target = box.SelectedIndex > 0 ? _targets[box.SelectedIndex] : string.Empty;
            Change(entry, entry.Column with { Name = target, Type = _table?.Column(target)?.Type ?? string.Empty, IsIncluded = target.Length != 0 });
            check.IsChecked = target.Length != 0;
            known.Text = entry.Column.Type;
        };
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
        return OpenListKeys.Add(box);
    }

    /// <summary>Remembers a change.</summary>
    /// <param name="entry">Column.</param>
    /// <param name="column">New state.</param>
    private void Change(MappingEntry entry, ImportColumn column)
    {
        if (entry.Column == column)
        {
            return;
        }

        entry.Column = column;
        _changed();
    }

    /// <summary>Selects or clears every column.</summary>
    /// <param name="included">Whether the columns are imported.</param>
    private void IncludeAll(bool included)
    {
        foreach (var entry in _entries)
        {
            entry.Column = entry.Column with { IsIncluded = included && (_table is null || entry.Column.Name.Length != 0) };
        }

        _list.ItemsSource = null;
        _list.ItemsSource = _entries;
        _changed();
    }
}
