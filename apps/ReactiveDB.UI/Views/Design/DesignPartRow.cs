// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>One key, reference, check, index or trigger, or a table that refers to this one.</summary>
internal sealed class DesignPartRow : UserControl, IDesignRow
{
    /// <summary>Space inside the button.</summary>
    private static readonly Thickness ButtonPadding = new(8, 5);

    /// <summary>The designer.</summary>
    private readonly TableDesigner _owner;

    /// <summary>Main text.</summary>
    private readonly TextBlock _text = Build.Text(string.Empty);

    /// <summary>The details.</summary>
    private readonly TextBlock _detail = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Button that shows the settings.</summary>
    private readonly Button _open = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        Padding = ButtonPadding,
        Background = Avalonia.Media.Brushes.Transparent,
    };

    /// <summary>Button that removes the part.</summary>
    private readonly Button _remove;

    /// <summary>Initializes a new instance of the <see cref="DesignPartRow"/> class.</summary>
    /// <param name="owner">Designer.</param>
    /// <param name="line">Place of the part.</param>
    private DesignPartRow(TableDesigner owner, DesignLine line)
    {
        _owner = owner;
        Line = line;
        _remove = Build.IconAction(Icons.Close, "Remove", () => owner.Remove(line));
    }

    /// <inheritdoc/>
    public DesignLine Line { get; }

    /// <inheritdoc/>
    public void Refresh()
    {
        if (Line.Index >= DesignLine.Count(_owner.Design, Line.Part))
        {
            return;
        }

        var (text, detail) = PartText.Describe(_owner.Design, Line);
        _text.Text = text;
        _detail.Text = detail;
        _detail.IsVisible = detail.Length != 0;
        AutomationProperties.SetName(_open, detail.Length == 0 ? text : $"{text}, {detail}");
        AutomationProperties.SetName(_remove, $"Remove {text}");
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Focus(DesignCell cell) => _open.Focus(Avalonia.Input.NavigationMethod.Tab);

    /// <summary>Creates a line.</summary>
    /// <param name="owner">Designer.</param>
    /// <param name="line">Place of the part.</param>
    /// <returns>The line.</returns>
    internal static DesignPartRow Create(TableDesigner owner, DesignLine line)
    {
        var row = new DesignPartRow(owner, line);
        var texts = new StackPanel();
        texts.Children.AddRange([row._text, row._detail]);
        row._open.Content = texts;
        row._open.Click += (_, _) => owner.Open(line);
        ToolTip.SetTip(row._open, line.Part is DesignPart.ReferencedBy ? "Open this table" : "Show or change the settings");
        var isTable = line.Part is DesignPart.ReferencedBy;
        row._open.IsEnabled = isTable || owner.CanEdit;
        row._remove.IsVisible = !isTable && owner.CanEdit;
        var layout = new DockPanel { HorizontalSpacing = DesignWidths.Gap };
        layout.Children.Add(Build.Docked(row._remove, Dock.Right));
        layout.Children.Add(row._open);
        row.Content = layout;
        row.Refresh();
        return row;
    }
}
