// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Heading of one kind of part with the button that adds one.</summary>
internal sealed class DesignHeading : UserControl, IDesignRow
{
    /// <summary>Size of the title.</summary>
    private const double TitleSize = 14;

    /// <summary>Space around the heading.</summary>
    private static readonly Thickness HeadingMargin = new(0, 14, 0, 4);

    /// <summary>The designer.</summary>
    private readonly TableDesigner _owner;

    /// <summary>Title with the number of parts.</summary>
    private readonly TextBlock _title = Build.Label(string.Empty);

    /// <summary>Names of the places of the columns.</summary>
    private DesignColumnText? _names;

    /// <summary>Button that adds a part.</summary>
    private Button? _add;

    /// <summary>Initializes a new instance of the <see cref="DesignHeading"/> class.</summary>
    /// <param name="owner">Designer.</param>
    /// <param name="line">Place of the heading.</param>
    private DesignHeading(TableDesigner owner, DesignLine line)
    {
        _owner = owner;
        Line = line;
        Margin = HeadingMargin;
        _title.FontSize = TitleSize;
        _title.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetHeadingLevel(_title, Build.SectionLevel);
    }

    /// <inheritdoc/>
    public DesignLine Line { get; }

    /// <inheritdoc/>
    public void Refresh()
    {
        var count = DesignLine.Count(_owner.Design, Line.Part);
        _title.Text = count == 0 ? PartText.Title(Line.Part) : $"{PartText.Title(Line.Part)} ({count:N0})";
        _names?.Refresh();
    }

    /// <inheritdoc/>
    public bool Focus(DesignCell cell) => _add?.Focus(Avalonia.Input.NavigationMethod.Tab) is true;

    /// <summary>Creates a heading.</summary>
    /// <param name="owner">Designer.</param>
    /// <param name="line">Place of the heading.</param>
    /// <returns>The heading.</returns>
    internal static DesignHeading Create(TableDesigner owner, DesignLine line)
    {
        var heading = new DesignHeading(owner, line);
        var layout = new StackPanel();
        var top = new DockPanel { HorizontalSpacing = DesignWidths.Gap };
        var add = PartText.Add(line.Part);
        if (owner.CanEdit && add.Length != 0)
        {
            heading._add = Build.Action(add, PartText.Explain(line.Part), () => owner.Add(line.Part));
            top.Children.Add(Build.Docked(heading._add, Dock.Right));
        }

        var texts = new StackPanel();
        texts.Children.AddRange([heading._title, Build.Text(PartText.Explain(line.Part), Palette.Muted)]);
        top.Children.Add(texts);
        layout.Children.Add(top);
        if (line.Part is DesignPart.Columns)
        {
            heading._names = DesignColumnText.CreateNames(owner);
            layout.Children.Add(heading._names);
        }

        heading.Content = layout;
        heading.Refresh();
        return heading;
    }
}
