// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Shows the choices of the user beside their answer, or one of them at a time when the page is narrow.</summary>
internal sealed class AskLayout : UserControl
{
    /// <summary>Page width below which only one part is visible.</summary>
    private const double CompactWidth = 660;

    /// <summary>Width of the choices.</summary>
    private const double ChoicesWidth = 340;

    /// <summary>Smallest width of both parts.</summary>
    private const double SmallestWidth = 240;

    /// <summary>Width of the splitter.</summary>
    private const double SplitterWidth = 4;

    /// <summary>Text size of the switch.</summary>
    private const double SwitchTextSize = 13;

    /// <summary>Height of the switch.</summary>
    private const double SwitchHeight = 30;

    /// <summary>Space beside the names in the switch.</summary>
    private static readonly Avalonia.Thickness SwitchPadding = new(12, 4);

    /// <summary>Selects the visible part of a narrow page.</summary>
    private readonly TabStrip _switch = new() { IsVisible = false };

    /// <summary>Holds both parts and the splitter.</summary>
    private readonly Grid _grid = new() { RowDefinitions = new("Auto,*"), ColumnDefinitions = new($"{ChoicesWidth},{SplitterWidth},*") };

    /// <summary>Changes the width of the choices.</summary>
    private readonly GridSplitter _splitter = new() { ResizeDirection = GridResizeDirection.Columns, Background = Brushes.Transparent };

    /// <summary>Choices of the user.</summary>
    private readonly Control _choices;

    /// <summary>Answer to the choices.</summary>
    private readonly Control _answer;

    /// <summary>Width of the choices before the page became narrow.</summary>
    private GridLength _width = new(ChoicesWidth);

    /// <summary>Whether only one part is visible.</summary>
    private bool _isCompact;

    /// <summary>Initializes a new instance of the <see cref="AskLayout"/> class.</summary>
    /// <param name="choices">Choices of the user.</param>
    /// <param name="answer">Answer to the choices.</param>
    private AskLayout(Control choices, Control answer)
    {
        _choices = choices;
        _answer = answer;
    }

    /// <summary>Gets a value indicating whether only one part is visible.</summary>
    internal bool IsCompact => _isCompact;

    /// <summary>Creates the layout.</summary>
    /// <param name="choices">Choices of the user with their name.</param>
    /// <param name="answer">Answer with its name.</param>
    /// <param name="split">Name under which the position of the splitter is remembered.</param>
    /// <param name="settings">Preferences.</param>
    /// <returns>The layout.</returns>
    internal static AskLayout Create((string Name, Control View) choices, (string Name, Control View) answer, string split, SettingsStore settings)
    {
        var layout = new AskLayout(choices.View, answer.View);
        foreach (var name in (ReadOnlySpan<string>)[choices.Name, answer.Name])
        {
            _ = layout._switch.Items.Add(new TabStripItem { Content = name, FontSize = SwitchTextSize, MinHeight = SwitchHeight, Padding = SwitchPadding });
        }

        AutomationProperties.SetName(layout._switch, "Parts of the page");
        layout._switch.SelectedIndex = 0;
        layout._switch.SelectionChanged += (_, _) => layout.Arrange();
        Grid.SetColumnSpan(layout._switch, layout._grid.ColumnDefinitions.Count);
        var (first, last) = (layout._grid.ColumnDefinitions[0], layout._grid.ColumnDefinitions[^1]);
        (first.MinWidth, last.MinWidth) = (SmallestWidth, SmallestWidth);
        var line = Build.Paint(new Border { Width = 1, IsHitTestVisible = false }, Border.BackgroundProperty, Palette.Line);
        layout._grid.Children.AddRange(
            [layout._switch, Build.Placed(choices.View, 1, 0), Build.Placed(line, 1, 1), Build.Placed(layout._splitter, 1, 1), Build.Placed(answer.View, 1, layout._grid.ColumnDefinitions.Count - 1)]);
        SplitMemory.Follow(layout._grid, layout._splitter, split, $"Width of {choices.Name}", settings);
        layout._width = first.Width;
        layout.Content = layout._grid;
        layout.SizeChanged += (_, e) => layout.Resize(e.NewSize.Width);
        return layout;
    }

    /// <summary>Shows one of the parts of a narrow page.</summary>
    /// <param name="answer">Whether to show the answer instead of the choices.</param>
    internal void Reveal(bool answer) => _switch.SelectedIndex = answer ? 1 : 0;

    /// <summary>Changes between one and two visible parts.</summary>
    /// <param name="width">Page width.</param>
    private void Resize(double width)
    {
        var compact = width < CompactWidth;
        if (compact == _isCompact)
        {
            return;
        }

        _isCompact = compact;
        var (first, last) = (_grid.ColumnDefinitions[0], _grid.ColumnDefinitions[^1]);
        if (compact)
        {
            _width = first.Width;
        }

        first.Width = compact ? new(1, GridUnitType.Star) : _width;
        (first.MinWidth, last.MinWidth) = compact ? (0, 0) : (SmallestWidth, SmallestWidth);
        Arrange();
    }

    /// <summary>Shows the selected part of a narrow page, or both.</summary>
    private void Arrange()
    {
        var answer = _switch.SelectedIndex == 1;
        _switch.IsVisible = _isCompact;
        _splitter.IsVisible = !_isCompact;
        _choices.IsVisible = !_isCompact || !answer;
        _answer.IsVisible = !_isCompact || answer;
        if (!_isCompact)
        {
            _grid.ColumnDefinitions[^1].Width = new(1, GridUnitType.Star);
            return;
        }

        _grid.ColumnDefinitions[0].Width = answer ? new(0) : new(1, GridUnitType.Star);
        _grid.ColumnDefinitions[^1].Width = answer ? new(1, GridUnitType.Star) : new(0);
    }
}
