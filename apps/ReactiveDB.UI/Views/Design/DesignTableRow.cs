// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Description of the table.</summary>
internal sealed class DesignTableRow : UserControl, IDesignRow
{
    /// <summary>The designer.</summary>
    private readonly TableDesigner _owner;

    /// <summary>The description.</summary>
    private readonly TextBox _comment = new() { IsUndoEnabled = false, TextWrapping = TextWrapping.Wrap, PlaceholderText = "What the rows of this table are" };

    /// <summary>Whether the text is being set to the current definition.</summary>
    private bool _isUpdating;

    /// <summary>Initializes a new instance of the <see cref="DesignTableRow"/> class.</summary>
    /// <param name="owner">Designer.</param>
    /// <param name="line">Place of the line.</param>
    private DesignTableRow(TableDesigner owner, DesignLine line)
    {
        _owner = owner;
        Line = line;
    }

    /// <inheritdoc/>
    public DesignLine Line { get; }

    /// <inheritdoc/>
    public void Refresh()
    {
        var text = _owner.Design.Current.Comment ?? string.Empty;
        if (text == (_comment.Text ?? string.Empty))
        {
            return;
        }

        _isUpdating = true;
        _comment.Text = text;
        _isUpdating = false;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Focus(DesignCell cell) => _comment.Focus(Avalonia.Input.NavigationMethod.Tab);

    /// <summary>Creates the line.</summary>
    /// <param name="owner">Designer.</param>
    /// <param name="line">Place of the line.</param>
    /// <returns>The line.</returns>
    internal static DesignTableRow Create(TableDesigner owner, DesignLine line)
    {
        var row = new DesignTableRow(owner, line) { Margin = new(0, DesignWidths.Gap, 0, 0) };
        row._comment.IsReadOnly = !owner.CanEdit;
        row._comment.TextChanged += (_, _) =>
        {
            if (!row._isUpdating)
            {
                owner.Design.Edit("comment", table => table with { Comment = string.IsNullOrWhiteSpace(row._comment.Text) ? null : row._comment.Text });
            }
        };
        row._comment.LostFocus += (_, _) => owner.Design.EndStep();
        row.Content = Build.Field(PartText.Title(line.Part), row._comment);
        row.Refresh();
        return row;
    }
}
