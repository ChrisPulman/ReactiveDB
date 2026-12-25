// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>One column that can be changed.</summary>
internal sealed class DesignColumnRow : UserControl, IDesignRow
{
    /// <summary>Text of an empty default of a column that numbers itself.</summary>
    private const string Numbered = "Automatic number";

    /// <summary>Text of an empty default.</summary>
    private const string NoDefault = "None";

    /// <summary>Space around the text of the type, which puts it on the line of the other texts.</summary>
    private static readonly Thickness TypePadding = new(5, 4, 0, 0);

    /// <summary>The designer.</summary>
    private readonly TableDesigner _owner;

    /// <summary>The places.</summary>
    private readonly DesignRowPanel _panel = new();

    /// <summary>Whether the column belongs to the primary key.</summary>
    private readonly ToggleButton _key = new() { Padding = new(Build.Gap), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };

    /// <summary>The name.</summary>
    private readonly TextBox _name = CreateBox();

    /// <summary>The type.</summary>
    private readonly ComboBox _type = new()
    {
        IsEditable = true,
        Padding = TypePadding,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Center,
    };

    /// <summary>Whether a value is needed.</summary>
    private readonly CheckBox _required = CreateCheck();

    /// <summary>Default value.</summary>
    private readonly TextBox _default = CreateBox();

    /// <summary>Whether values may occur only once.</summary>
    private readonly CheckBox _unique = CreateCheck();

    /// <summary>The description.</summary>
    private readonly TextBox _comment = CreateBox();

    /// <summary>Menu button.</summary>
    private readonly Button _more;

    /// <summary>Whether the controls are being set to the current definition.</summary>
    private bool _isUpdating;

    /// <summary>Initializes a new instance of the <see cref="DesignColumnRow"/> class.</summary>
    /// <param name="owner">Designer.</param>
    /// <param name="line">Place of the column.</param>
    private DesignColumnRow(TableDesigner owner, DesignLine line)
    {
        _owner = owner;
        Line = line;
        _more = Build.IconAction(Icons.More, "More settings of the column", ShowMenu);
    }

    /// <inheritdoc/>
    public DesignLine Line { get; }

    /// <summary>Gets the shown column.</summary>
    private ColumnModel Column => _owner.Design.Current.Columns[Line.Index];

    /// <inheritdoc/>
    public void Refresh()
    {
        var table = _owner.Design.Current;
        if (Line.Index >= table.Columns.Count)
        {
            return;
        }

        var column = Column;
        _isUpdating = true;
        _panel.Show(_owner.Visible);
        _key.IsChecked = DesignEdits.IsPrimary(table, column.Name);
        var name = string.IsNullOrWhiteSpace(column.Name) ? string.Empty : column.Name;
        if (!Shows(_name.Text, name))
        {
            _name.Text = name;
        }

        if (!Shows(_type.Text, column.Type))
        {
            _type.Text = column.Type;
        }

        _type.IsEnabled = DesignEdits.HasType(column, _owner.Design.Dialect);
        _type.PlaceholderText = _type.IsEnabled ? string.Empty : "From the formula";

        _required.IsChecked = column.Required;
        _unique.IsChecked = DesignEdits.IsUnique(table, column.Name);
        Set(_default, column.Default ?? string.Empty);
        _default.IsEnabled = column.Computed is null;
        _default.PlaceholderText = column switch
        {
            { Computed: { } formula } => $"Computed: {formula}",
            { IsIdentity: true } => Numbered,
            _ => NoDefault,
        };
        Set(_comment, column.Comment ?? string.Empty);
        ShowProblem(_owner.ProblemOf(Line.Index));
        _isUpdating = false;
    }

    /// <inheritdoc/>
    public bool Focus(DesignCell cell)
    {
        var target = (_owner.Visible & cell) == 0 ? _name : _panel[cell];
        if (!target.Focus(Avalonia.Input.NavigationMethod.Tab))
        {
            return false;
        }

        if (target is TextBox box)
        {
            box.SelectAll();
        }

        return true;
    }

    /// <summary>Creates a line.</summary>
    /// <param name="owner">Designer.</param>
    /// <param name="line">Place of the column.</param>
    /// <returns>The line.</returns>
    internal static DesignColumnRow Create(TableDesigner owner, DesignLine line)
    {
        var row = new DesignColumnRow(owner, line);
        row._key.Content = Build.Icon(Icons.Key, Palette.Muted);
        OpenListKeys.Add(row._type).ItemsSource = owner.Types;
        row._type.ItemTemplate = new FuncDataTemplate<FormChoice>(static (choice, _) => CreateType(choice));
        row.NameControls();
        row.Listen();
        foreach (var (cell, control) in (ReadOnlySpan<(DesignCell, Control)>)[
            (DesignCell.Key, row._key),
            (DesignCell.Name, row._name),
            (DesignCell.Type, row._type),
            (DesignCell.Required, row._required),
            (DesignCell.Default, row._default),
            (DesignCell.Unique, row._unique),
            (DesignCell.Comment, row._comment),
            (DesignCell.More, row._more)])
        {
            row._panel.Add(cell, control);
        }

        row.Content = row._panel;
        row.Refresh();
        return row;
    }

    /// <summary>Finds the place that has a control.</summary>
    /// <param name="control">Control inside the line, or inside one of its fields.</param>
    /// <returns>The place with its field, or null.</returns>
    internal (DesignCell Cell, Control? Field) Find(Control control)
    {
        var field = control;
        while (field is not null && _panel.Of(field) is DesignCell.None)
        {
            field = field.GetVisualParent() as Control;
        }

        return (field is null ? DesignCell.None : _panel.Of(field), field);
    }

    /// <summary>Creates a text field without its own undo steps, because the designer has steps for the whole table.</summary>
    /// <returns>The field.</returns>
    private static TextBox CreateBox() => new() { IsUndoEnabled = false, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };

    /// <summary>Creates a check box without text.</summary>
    /// <returns>The check box.</returns>
    private static CheckBox CreateCheck() => new() { HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 0, Padding = default };

    /// <summary>Creates one line of the type list.</summary>
    /// <param name="choice">Type with its meaning.</param>
    /// <returns>The line.</returns>
    private static DockPanel CreateType(FormChoice? choice)
    {
        var line = new DockPanel { HorizontalSpacing = DesignWidths.Gap + DesignWidths.Gap };
        line.Children.Add(Build.Docked(Build.Label(choice?.Detail ?? string.Empty, Palette.Muted), Dock.Right));
        line.Children.Add(Build.Label(choice?.Text ?? string.Empty));
        return line;
    }

    /// <summary>Changes a text only when it differs, so that the cursor stays where it is.</summary>
    /// <param name="box">Field.</param>
    /// <param name="text">Text.</param>
    private static void Set(TextBox box, string text)
    {
        if ((box.Text ?? string.Empty) != text)
        {
            box.Text = text;
        }
    }

    /// <summary>Reports whether a field shows a name already. A space at the end does not belong to the name, but it stays, because another word can follow.</summary>
    /// <param name="shown">Text of the field.</param>
    /// <param name="name">Name.</param>
    /// <returns>Whether the field can stay as it is.</returns>
    private static bool Shows(string? shown, string name) => (shown ?? string.Empty).Trim() == name;

    /// <summary>Converts an empty text to a missing one.</summary>
    /// <param name="text">Text.</param>
    /// <returns>The text, or null.</returns>
    private static string? Optional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    /// <summary>Names the controls for people who cannot see their position.</summary>
    private void NameControls()
    {
        var number = Line.Index + 1;
        AutomationProperties.SetName(_key, $"Column {number} belongs to the primary key");
        AutomationProperties.SetName(_name, $"Name of column {number}");
        AutomationProperties.SetName(_type, $"Type of column {number}");
        AutomationProperties.SetName(_required, $"Column {number} needs a value");
        AutomationProperties.SetName(_default, $"Default of column {number}");
        AutomationProperties.SetName(_unique, $"Values of column {number} are unique");
        AutomationProperties.SetName(_comment, $"Description of column {number}");
        AutomationProperties.SetName(_more, $"More settings of column {number}");
        ToolTip.SetTip(_key, "Primary key: identifies each row");
        _name.PlaceholderText = "Column name";
    }

    /// <summary>Changes the definition when a control changes.</summary>
    private void Listen()
    {
        var place = Line.Index;
        _key.IsCheckedChanged += (_, _) =>
        {
            _ = Build.Paint((Glyph)_key.Content!, Glyph.FillProperty, _key.IsChecked is true ? Palette.OnAccent : Palette.Muted);
            Edit(null, table => DesignEdits.SetPrimary(table, place, _key.IsChecked is true, _owner.Design.Dialect));
        };
        _name.TextChanged += (_, _) => Edit($"name {place}", table => DesignEdits.Rename(table, place, _name.Text?.Trim() ?? string.Empty, _owner.Design.Dialect));
        _type.PropertyChanged += (_, e) =>
        {
            if (e.Property != ComboBox.TextProperty)
            {
                return;
            }

            Edit($"type {place}", table => DesignEdits.SetType(table, place, _type.Text?.Trim() ?? string.Empty));
            ToolTip.SetTip(_type, Optional(TypeMeaning.Of(_type.Text ?? string.Empty, _owner.Design.Dialect)));
        };
        _required.IsCheckedChanged += (_, _) => Edit(null, table => DesignEdits.Set(table, place, table.Columns[place] with { Required = _required.IsChecked is true }));
        _default.TextChanged += (_, _) => Edit($"default {place}", table =>
        {
            var column = table.Columns[place];
            var text = Optional(_default.Text);
            return DesignEdits.Set(table, place, column with { Default = text, IsIdentity = column.IsIdentity && text is null });
        });
        _unique.IsCheckedChanged += (_, _) => Edit(null, table => DesignEdits.SetUnique(table, place, _unique.IsChecked is true));
        _comment.TextChanged += (_, _) => Edit($"comment {place}", table => DesignEdits.Set(table, place, table.Columns[place] with { Comment = Optional(_comment.Text) }));
        LostFocus += (_, _) => _owner.Design.EndStep();
    }

    /// <summary>Changes the definition, unless the control only shows it.</summary>
    /// <param name="place">Place of the change, or null for a step of its own.</param>
    /// <param name="change">Change.</param>
    private void Edit(string? place, Func<TableModel, TableModel> change)
    {
        if (!_isUpdating && Line.Index < _owner.Design.Current.Columns.Count)
        {
            _owner.Design.Edit(place, change);
        }
    }

    /// <summary>Marks a name with a mistake.</summary>
    /// <param name="problem">Message, or null.</param>
    private void ShowProblem(string? problem)
    {
        _ = Build.Paint(_name, BorderBrushProperty, problem is null ? Palette.Border : Palette.Danger);
        ToolTip.SetTip(_name, problem);
        AutomationProperties.SetHelpText(_name, problem);
    }

    /// <summary>Shows the menu of the column.</summary>
    private void ShowMenu()
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var item in _owner.ColumnMenu(Line))
        {
            _ = menu.Items.Add(item);
        }

        menu.ShowAt(_more);
    }
}
