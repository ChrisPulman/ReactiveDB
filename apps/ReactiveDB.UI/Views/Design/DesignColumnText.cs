// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>One column that can only be read, or the names of the places.</summary>
internal sealed class DesignColumnText : UserControl, IDesignRow
{
    /// <summary>Height of the line.</summary>
    private const double RowHeight = 28;

    /// <summary>The designer.</summary>
    private readonly TableDesigner _owner;

    /// <summary>The places.</summary>
    private readonly DesignRowPanel _panel = new();

    /// <summary>Initializes a new instance of the <see cref="DesignColumnText"/> class.</summary>
    /// <param name="owner">Designer.</param>
    /// <param name="line">Place of the column.</param>
    private DesignColumnText(TableDesigner owner, DesignLine line)
    {
        _owner = owner;
        Line = line;
        Content = _panel;
        MinHeight = RowHeight;
    }

    /// <inheritdoc/>
    public DesignLine Line { get; }

    /// <inheritdoc/>
    public void Refresh()
    {
        var table = _owner.Design.Current;
        if (!Line.IsHeading && Line.Index < table.Columns.Count)
        {
            Show(table, table.Columns[Line.Index]);
        }

        _panel.Show(_owner.Visible);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Focus(DesignCell cell) => Focus(Avalonia.Input.NavigationMethod.Tab);

    /// <summary>Creates a line for a column.</summary>
    /// <param name="owner">Designer.</param>
    /// <param name="line">Place of the column.</param>
    /// <returns>The line.</returns>
    internal static DesignColumnText Create(TableDesigner owner, DesignLine line)
    {
        var row = new DesignColumnText(owner, line) { Focusable = true };
        row._panel.Add(DesignCell.Key, new Panel { Children = { Build.Icon(Icons.Key, Palette.Accent) } });
        foreach (var cell in (ReadOnlySpan<DesignCell>)[DesignCell.Name, DesignCell.Type, DesignCell.Required, DesignCell.Default, DesignCell.Unique, DesignCell.Comment])
        {
            row._panel.Add(cell, Build.Label(string.Empty, cell is DesignCell.Name ? Palette.Text : Palette.Muted));
        }

        row._panel.Add(DesignCell.More, new Panel());
        row.Refresh();
        return row;
    }

    /// <summary>Creates the names of the places.</summary>
    /// <param name="owner">Designer.</param>
    /// <returns>The line.</returns>
    internal static DesignColumnText CreateNames(TableDesigner owner)
    {
        var row = new DesignColumnText(owner, new(DesignPart.Columns));
        row.Add(DesignCell.Key, "Key");
        row.Add(DesignCell.Name, "Name");
        row.Add(DesignCell.Type, "Type");
        row.Add(DesignCell.Required, "Required");
        row.Add(DesignCell.Default, "Default");
        row.Add(DesignCell.Unique, "Unique");
        row.Add(DesignCell.Comment, "Description");
        row._panel.Add(DesignCell.More, new Panel());
        row.Refresh();
        return row;
    }

    /// <summary>Describes where a missing value comes from.</summary>
    /// <param name="column">Column.</param>
    /// <returns>The text.</returns>
    private static string Default(ColumnModel column) => column switch
    {
        { Computed: { } formula } => $"Computed: {formula}",
        { IsIdentity: true } => "Automatic number",
        _ => column.Default ?? string.Empty,
    };

    /// <summary>Adds the name of a place.</summary>
    /// <param name="cell">The place.</param>
    /// <param name="text">Name.</param>
    private void Add(DesignCell cell, string text)
    {
        _panel.Add(cell, Build.Label(text, Palette.Muted));
        ToolTip.SetTip(_panel[cell], text);
    }

    /// <summary>Shows a column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="column">Column.</param>
    private void Show(TableModel table, ColumnModel column)
    {
        var isPrimary = DesignEdits.IsPrimary(table, column.Name);
        ((Panel)_panel[DesignCell.Key]).Children[0].IsVisible = isPrimary;
        Set(DesignCell.Name, column.Name);
        Set(DesignCell.Type, column.Type);
        Set(DesignCell.Required, column.Required ? "Required" : string.Empty);
        Set(DesignCell.Default, Default(column));
        Set(DesignCell.Unique, DesignEdits.IsUnique(table, column.Name) ? "Unique" : string.Empty);
        Set(DesignCell.Comment, column.Comment ?? string.Empty);
        AutomationProperties.SetName(this, $"{column.Name}, {column.Type}{(isPrimary ? ", primary key" : string.Empty)}{(column.Required ? ", required" : string.Empty)}");
    }

    /// <summary>Changes the text of a place.</summary>
    /// <param name="cell">The place.</param>
    /// <param name="text">Text.</param>
    private void Set(DesignCell cell, string text)
    {
        ((TextBlock)_panel[cell]).Text = text;
        ToolTip.SetTip(_panel[cell], text.Length == 0 ? null : text);
    }
}
