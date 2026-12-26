// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Shows everything that is known about one column. When more rows were read, the keyboard and the visible part stay, and a button that is held down keeps its click.</summary>
internal sealed class ProfileDetails : UserControl
{
    /// <summary>Space around the content.</summary>
    private const double Space = 12;

    /// <summary>Space between related lines.</summary>
    private const double SmallSpace = 3;

    /// <summary>Height of the distribution.</summary>
    private const double ChartHeight = 170;

    /// <summary>Height of the bar of a share.</summary>
    private const double BarHeight = 4;

    /// <summary>Text size of the column name.</summary>
    private const double TitleSize = 16;

    /// <summary>Opens a query with a title.</summary>
    private readonly Action<string, string> _open;

    /// <summary>Shows the rows with a value in a column.</summary>
    private readonly Action<ColumnSummary, object?> _show;

    /// <summary>Moves the keyboard when the control that had it does not exist any more.</summary>
    private readonly Action _leave;

    /// <summary>Scrolls the facts.</summary>
    private readonly ScrollViewer _scroll = new();

    /// <summary>Waits while a button is held down.</summary>
    private readonly PressGuard _guard;

    /// <summary>Rows that the profile describes.</summary>
    private ProfileTarget _target;

    /// <summary>Displayed column, or null.</summary>
    private ColumnSummary? _column;

    /// <summary>Initializes a new instance of the <see cref="ProfileDetails"/> class.</summary>
    /// <param name="target">Rows that the profile describes.</param>
    /// <param name="open">Opens a query with a title.</param>
    /// <param name="show">Shows the rows with a value in a column.</param>
    /// <param name="leave">Moves the keyboard when the control that had it does not exist any more.</param>
    internal ProfileDetails(ProfileTarget target, Action<string, string> open, Action<ColumnSummary, object?> show, Action leave)
    {
        _target = target;
        _open = open;
        _show = show;
        _leave = leave;
        _guard = PressGuard.Create(this);
        Content = _scroll;
    }

    /// <summary>Gets the chart of the distribution, or null when the column has none.</summary>
    internal ChartView? Chart { get; private set; }

    /// <summary>Gets or sets the function that reads every value of the column.</summary>
    internal Action<ColumnSummary>? Complete { get; set; }

    /// <summary>Displays a column, as soon as no button of the present one is held down.</summary>
    /// <param name="target">Rows that the profile describes.</param>
    /// <param name="column">Summary.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Show(ProfileTarget target, ColumnSummary column) => _guard.Run(() =>
    {
        if (ReferenceEquals(target, _target) && ReferenceEquals(column, _column))
        {
            // The numbers of another column have arrived.
            return;
        }

        var hadKeyboard = FocusFinder.IsWithin(this);
        var place = (FocusFinder.Current(this) as Control)?.Tag as string;
        var isOther = _column?.Name != column.Name;
        (_target, _column) = (target, column);
        _scroll.Content = CreateContent(column);
        if (isOther)
        {
            _scroll.Offset = default;
        }

        if (!hadKeyboard)
        {
            return;
        }

        UpdateLayout();
        if (place is null || Find(place) is not { } control || !FocusFinder.Focus(control))
        {
            _leave();
        }
    });

    /// <summary>Marks a control, so that the keyboard finds it again when there are other numbers.</summary>
    /// <typeparam name="T">Type of the control.</typeparam>
    /// <param name="control">Control that accepts the keyboard.</param>
    /// <param name="mark">What it stands for.</param>
    /// <returns>The same control.</returns>
    private static T Marked<T>(T control, string mark)
        where T : Control
    {
        control.Tag = mark;
        return control;
    }

    /// <summary>Lists the facts.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>Names beside values.</returns>
    private static Grid Facts(ColumnSummary column)
    {
        var facts = ProfileText.Facts(column);
        var grid = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = Space, RowSpacing = SmallSpace };
        for (var index = 0; index < facts.Count; index++)
        {
            grid.RowDefinitions.Add(new(GridLength.Auto));
            var value = Marked(new SelectableTextBlock { Text = facts[index].Value, TextWrapping = TextWrapping.Wrap }, $"fact:{facts[index].Name}");
            AutomationProperties.SetName(value, $"{facts[index].Name} {facts[index].Value}");
            grid.Children.Add(Build.Placed(Build.Label(facts[index].Name, Palette.Muted), index, 0));
            grid.Children.Add(Build.Placed(Build.Paint(value, TextBlock.ForegroundProperty, Palette.Text), index, 1));
        }

        return grid;
    }

    /// <summary>Creates the heading of a part.</summary>
    /// <param name="text">Heading.</param>
    /// <param name="scope">Rows behind the part.</param>
    /// <returns>Two lines.</returns>
    private static StackPanel Heading(string text, string scope)
    {
        var heading = Build.Label(text);
        heading.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetHeadingLevel(heading, Build.SectionLevel + 1);
        var note = Build.Text(scope, Palette.Muted);
        note.FontSize = ChartFont.Small;
        return new() { Children = { heading, note } };
    }

    /// <summary>Finds a marked control.</summary>
    /// <param name="place">What it stands for.</param>
    /// <returns>The control, or null.</returns>
    private Control? Find(string place)
    {
        foreach (var visual in _scroll.GetVisualDescendants())
        {
            if (visual is Control { Tag: string mark } control && mark == place)
            {
                return control;
            }
        }

        return null;
    }

    /// <summary>Creates everything about a column.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>The parts below each other.</returns>
    private StackPanel CreateContent(ColumnSummary column)
    {
        var name = Build.Label(column.Name);
        name.FontSize = TitleSize;
        name.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetHeadingLevel(name, Build.SectionLevel);
        var content = new StackPanel { Spacing = Space, Margin = new(Space) };
        var type = Build.Label(column.Type, Palette.Muted);
        type.IsVisible = column.Type.Length != 0;
        content.Children.Add(new StackPanel { Spacing = SmallSpace, Children = { name, type } });
        AddHints(column, content);
        content.Children.Add(Facts(column));
        AddChart(column, content);
        AddValues(column, content);
        if (column.IsSampled && _target.CanRepeat && Complete is not null)
        {
            var complete = Marked(Build.Action("Read every value", "Read the whole column for its complete distribution and frequent values", () => Complete(column)), "all");
            complete.HorizontalAlignment = HorizontalAlignment.Left;
            content.Children.Add(complete);
        }

        return content;
    }

    /// <summary>Adds the hints with their rows.</summary>
    /// <param name="column">Summary.</param>
    /// <param name="content">Receives the lines.</param>
    private void AddHints(ColumnSummary column, StackPanel content)
    {
        var hints = _target.CanFilter ? QualityHint.Find(column) : QualityHint.Find(column).ConvertAll(static hint => hint with { Action = QualityAction.None });
        if (hints.Count == 0)
        {
            return;
        }

        var list = new StackPanel { Spacing = SmallSpace };
        foreach (var hint in hints)
        {
            var line = new DockPanel { HorizontalSpacing = Build.Gap };
            if (Rows(column, hint) is { } showRows)
            {
                line.Children.Add(Build.Docked(Marked(Build.Action("Show rows", $"Show the rows: {hint.Text}", showRows), $"hint:{hint.Action}"), Dock.Right));
            }

            var text = ProfileRow.Hint(hint);
            if (text.Children[^1] is TextBlock sentence)
            {
                sentence.TextWrapping = TextWrapping.Wrap;
            }

            line.Children.Add(text);
            list.Children.Add(line);
        }

        content.Children.Add(list);
    }

    /// <summary>Finds the rows of a hint.</summary>
    /// <param name="column">Summary.</param>
    /// <param name="hint">Hint.</param>
    /// <returns>Shows the rows, or null when the hint needs none.</returns>
    private Action? Rows(ColumnSummary column, QualityHint hint) => (hint.Action, QualityHint.Limits(column)) switch
    {
        (QualityAction.Missing, _) => () => _show(column, null),
        (QualityAction.Repeated, _) => () => _open(_target.RepeatedSql(column.Name), column.Name),
        (QualityAction.Outside, { } limits) => () => _open(_target.OutsideSql(column.Name, limits.From, limits.To), column.Name),
        _ => null,
    };

    /// <summary>Adds the distribution.</summary>
    /// <param name="column">Summary.</param>
    /// <param name="content">Receives the chart.</param>
    private void AddChart(ColumnSummary column, StackPanel content)
    {
        Chart = null;
        if (column.Histogram is not { IsEmpty: false } model)
        {
            return;
        }

        Chart = Marked(ChartView.Create(), "chart");
        Chart.Height = ChartHeight;
        Chart.Show(model);
        content.Children.Add(new StackPanel { Spacing = Build.Gap, Children = { Heading("Distribution", ProfileText.Scope(column)), Chart } });
    }

    /// <summary>Adds the most frequent values.</summary>
    /// <param name="column">Summary.</param>
    /// <param name="content">Receives the list.</param>
    private void AddValues(ColumnSummary column, StackPanel content)
    {
        if (column.Top is not [{ Count: > 1 }, ..])
        {
            return;
        }

        var scope = column.IsTopEstimate ? $"{ProfileText.Scope(column)} The counts can be higher." : ProfileText.Scope(column);
        var list = new StackPanel { Children = { Heading("Most frequent values", scope) } };
        foreach (var value in column.Top)
        {
            list.Children.Add(Value(column, value));
        }

        content.Children.Add(list);
    }

    /// <summary>Creates a button for a frequent value.</summary>
    /// <param name="column">Summary.</param>
    /// <param name="value">Value and its rows.</param>
    /// <returns>The button that opens the rows.</returns>
    private Button Value(ColumnSummary column, ValueCount value)
    {
        var share = (double)value.Count / Math.Max(1, column.Sampled);
        var count = $"{value.Count:N0} ({ProfileText.Percent(share)})";
        var line = new DockPanel { HorizontalSpacing = Build.Gap };
        line.Children.Add(Build.Docked(Build.Label(count, Palette.Muted), Dock.Right));
        line.Children.Add(Build.Label(value.Text.Length == 0 ? "(empty text)" : value.Text));
        var button = Marked(Build.Action(string.Empty, "Show these rows", () => _show(column, value.Value)), $"value:{value.Text}");
        button.Content = new StackPanel { Spacing = 1, Children = { line, ShareBar.Create(share, BarHeight) } };
        button.Background = Brushes.Transparent;
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.BorderBrush = Brushes.Transparent;
        button.Padding = new(SmallSpace);

        // Another query cannot name one of two columns with the same name.
        button.IsHitTestVisible = _target.CanFilter;
        button.Focusable = _target.CanFilter;
        AutomationProperties.SetName(button, $"{value.Text}, {StatusText.Rows(value.Count)}, {ProfileText.Percent(share)}");
        return button;
    }
}
