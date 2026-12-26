// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Admin;

/// <summary>A framed part of an overview with its own progress and failure.</summary>
internal sealed class OverviewPartView : UserControl
{
    /// <summary>Most rows shown before the complete list.</summary>
    private const int MaximumRows = 8;

    /// <summary>Most columns shown.</summary>
    private const int MaximumColumns = 5;

    /// <summary>Width of the names compared with that of other texts.</summary>
    private const double NameWeight = 2;

    /// <summary>Space that a character of a title needs.</summary>
    private const double CharacterWidth = 8;

    /// <summary>Space that a character of a short text needs, which is often in capitals.</summary>
    private const double CapitalWidth = 10;

    /// <summary>Longest text that a column always has room for, such as ONLINE. Longer ones can be cut off.</summary>
    private const int ShortText = 8;

    /// <summary>Space that the columns of the small list share in a part that is beside another one. Columns that do not fit are only in the complete list.</summary>
    private const double ListWidth = 460;

    /// <summary>Space between facts.</summary>
    private const double FactGap = 22;

    /// <summary>Space between lines of facts.</summary>
    private const double LineGap = 12;

    /// <summary>Largest width of a fact. Longer values wrap.</summary>
    private const double FactWidth = 260;

    /// <summary>Size of the value of a fact.</summary>
    private const double ValueSize = 15;

    /// <summary>Height of the bar of a limit.</summary>
    private const double BarHeight = 4;

    /// <summary>Share of a limit that deserves a warning.</summary>
    private const double WarningShare = 0.5;

    /// <summary>Share of a limit that is dangerous.</summary>
    private const double DangerShare = 0.9;

    /// <summary>Space inside the frame.</summary>
    private static readonly Thickness FramePadding = new(14, 10, 14, 12);

    /// <summary>Corners of the frame.</summary>
    private static readonly CornerRadius FrameCorners = new(6);

    /// <summary>Space around a cell of the small list.</summary>
    private static readonly Thickness CellMargin = new(0, 2, 14, 2);

    /// <summary>Described part.</summary>
    private readonly OverviewPart _part;

    /// <summary>Connects the part to its page.</summary>
    private readonly IOverviewActions _actions;

    /// <summary>Progress, failure or facts.</summary>
    private readonly StackPanel _body = new() { Spacing = LineGap };

    /// <summary>Creates the content again after a read.</summary>
    private readonly Rebuilder _content;

    /// <summary>Initializes a new instance of the <see cref="OverviewPartView"/> class.</summary>
    /// <param name="part">Part.</param>
    /// <param name="actions">Runs what the user selects.</param>
    private OverviewPartView(OverviewPart part, IOverviewActions actions)
    {
        _part = part;
        _actions = actions;
        _content = Rebuilder.Create(_body, Leave);
    }

    /// <summary>Gets a value indicating whether the user sees the full width.</summary>
    internal bool IsWide => _part.IsWide;

    /// <summary>Creates the view of a part.</summary>
    /// <param name="part">Part.</param>
    /// <param name="actions">Runs what the user selects.</param>
    /// <returns>The view, which is empty until it is loaded.</returns>
    internal static OverviewPartView Create(OverviewPart part, IOverviewActions actions)
    {
        var heading = Build.Label(part.Title);
        heading.FontWeight = FontWeight.SemiBold;
        AutomationProperties.SetHeadingLevel(heading, Build.SectionLevel);
        var head = new DockPanel();
        if (part.Report.Length != 0)
        {
            var all = Build.Action("Show all", $"Show the complete list: {part.Title.ToLowerInvariant()}", () => actions.ShowReport(part.Report));
            AutomationProperties.SetName(all, $"Show all: {part.Title}");
            head.Children.Add(Build.Docked(all, Dock.Right));
        }

        head.Children.Add(heading);
        var view = new OverviewPartView(part, actions);
        var content = new StackPanel { Spacing = Build.Gap };
        content.Children.AddRange([head, view._body]);
        view._body.Children.Add(Build.Text("Loading…", Palette.Muted));
        var frame = new Border { BorderThickness = new(1), CornerRadius = FrameCorners, Padding = FramePadding, Child = content };
        view.Content = Build.Paint(Build.Paint(frame, Border.BorderBrushProperty, Palette.Line), Border.BackgroundProperty, Palette.Chrome);
        AutomationProperties.SetName(view, part.Title);
        return view;
    }

    /// <summary>Reads the part on a worker and shows it.</summary>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Completion of the update.</returns>
    internal async Task LoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var content = await Task.Run(() => _part.Load(cancellationToken), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _content.Run(() => Show(content));
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            // The page was closed or a newer read replaced this one. Some sources report that as a failure of their own.
            return;
        }
        catch (Exception error)
        {
            _content.Run(() =>
            {
                var panel = new ErrorPanel { Margin = new(-FramePadding.Left, 0) };
                panel.Show(ErrorText.Describe(error, null), null);
                _body.Children.Clear();
                _body.Children.Add(panel);
            });
        }
    }

    /// <summary>Creates a fact with its name above its value.</summary>
    /// <param name="fact">Fact.</param>
    /// <returns>The control.</returns>
    private static StackPanel CreateFact(AdminFact fact)
    {
        var value = Build.Paint(
            new SelectableTextBlock { Text = fact.Value, FontSize = ValueSize, TextWrapping = TextWrapping.Wrap },
            TextBlock.ForegroundProperty,
            Palette.Text);
        AutomationProperties.SetName(value, $"{fact.Name}: {fact.Value}");
        var panel = new StackPanel { MaxWidth = FactWidth };
        panel.Children.AddRange([Build.Label(fact.Name, Palette.Muted), value]);
        if (fact.Share is { } share)
        {
            var bar = new ProgressBar { Maximum = 1, Value = Math.Clamp(share, 0, 1), MinHeight = BarHeight, Height = BarHeight, MinWidth = 0, Margin = new(0, BarHeight, 0, 0) };
            AutomationProperties.SetName(bar, $"{fact.Name}, share of the limit");
            panel.Children.Add(Build.Paint(bar, Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, ColorOf(share)));
        }

        if (fact.Help.Length != 0)
        {
            panel.Background = Brushes.Transparent;
            ToolTip.SetTip(panel, fact.Help);
            AutomationProperties.SetHelpText(value, fact.Help);
        }

        return panel;
    }

    /// <summary>Selects the color of the bar of a limit.</summary>
    /// <param name="share">Used share.</param>
    /// <returns>Palette key.</returns>
    private static string ColorOf(double share) => share switch
    {
        >= DangerShare => Palette.Danger,
        >= WarningShare => Palette.Changed,
        _ => Palette.Accent,
    };

    /// <summary>Selects the color of a finding.</summary>
    /// <param name="level">Importance.</param>
    /// <returns>Palette key.</returns>
    private static string ColorOf(FindingLevel level) => level switch
    {
        FindingLevel.Danger => Palette.Danger,
        FindingLevel.Warning => Palette.Changed,
        _ => Palette.Accent,
    };

    /// <summary>Puts numbers to the right, so that they can be compared.</summary>
    /// <param name="table">List.</param>
    /// <param name="column">Column.</param>
    /// <returns>The place of its texts.</returns>
    private static HorizontalAlignment AlignmentOf(AdminTable table, int column) => table.IsNumeric(column) ? HorizontalAlignment.Right : HorizontalAlignment.Left;

    /// <summary>Divides the width between texts, which can be cut off, and gives numbers the space that they need.</summary>
    /// <param name="table">List.</param>
    /// <param name="column">Column.</param>
    /// <returns>The width of the column.</returns>
    private static GridLength WidthOf(AdminTable table, int column)
    {
        if (column == 0)
        {
            return new(NameWeight, GridUnitType.Star);
        }

        return table.IsNumeric(column) ? GridLength.Auto : GridLength.Star;
    }

    /// <summary>Counts the columns that have room, so that the names stay readable.</summary>
    /// <param name="table">List.</param>
    /// <returns>Number of the first columns that are shown.</returns>
    private static int CountOf(AdminTable table)
    {
        var width = 0D;
        for (var column = 0; column < Math.Min(MaximumColumns, table.Columns.Count); column++)
        {
            width += MinimumOf(table, column);
            if (width > ListWidth)
            {
                return column;
            }
        }

        return Math.Min(MaximumColumns, table.Columns.Count);
    }

    /// <summary>Reserves space for the title of a column and its short texts. Long names are cut off.</summary>
    /// <param name="table">List.</param>
    /// <param name="column">Column.</param>
    /// <returns>The smallest width.</returns>
    private static double MinimumOf(AdminTable table, int column)
    {
        var isPlain = column == 0 || table.IsNumeric(column);
        var width = table.Columns[column].Title.Length * CharacterWidth;
        for (var index = 0; index < Math.Min(MaximumRows, table.Rows.Length); index++)
        {
            var length = TextOf(table.Row(index), column).Length;
            var shown = column == 0 ? Math.Min(length, ShortText) : length;
            width = shown > ShortText ? width : Math.Max(width, shown * (isPlain ? CharacterWidth : CapitalWidth));
        }

        return width + CellMargin.Right;
    }

    /// <summary>Formats a value.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    /// <returns>Its text, which is empty without a value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string TextOf(AdminRow row, int column) => AdminText.Format(column < row.Values.Length ? row.Values[column] : null, row.Table.Columns[column].Format);

    /// <summary>Gives the keyboard to the button of the part, or to the page, because the content has nothing to press any more.</summary>
    private void Leave()
    {
        if (!FocusFinder.Focus(this))
        {
            _actions.Focus();
        }
    }

    /// <summary>Shows content.</summary>
    /// <param name="content">Content.</param>
    private void Show(OverviewContent content)
    {
        _body.Children.Clear();
        foreach (var finding in content.Findings)
        {
            _body.Children.Add(CreateFinding(finding));
        }

        if (content.Facts.Count != 0)
        {
            var facts = new WrapPanel { ItemSpacing = FactGap, LineSpacing = LineGap };
            foreach (var fact in content.Facts)
            {
                facts.Children.Add(CreateFact(fact));
            }

            _body.Children.Add(facts);
        }

        if (content.Table is { Rows.Length: > 0 } table)
        {
            _body.Children.Add(CreateTable(table));
            if (table.Rows.Length > MaximumRows)
            {
                _body.Children.Add(Build.Text($"{MaximumRows:N0} of {StatusText.Rows(table.Rows.Length)} are shown.", Palette.Muted));
            }
        }

        if (_body.Children.Count == 0)
        {
            _body.Children.Add(Build.Text(content.Empty.Length == 0 ? "Nothing to show." : content.Empty, Palette.Muted));
        }
    }

    /// <summary>Creates a remark with its advice.</summary>
    /// <param name="finding">Remark.</param>
    /// <returns>The control.</returns>
    private DockPanel CreateFinding(AdminFinding finding)
    {
        var title = Build.Text(finding.Title);
        title.FontWeight = FontWeight.SemiBold;
        var texts = new StackPanel();
        texts.Children.AddRange([title, Build.Text(finding.Text, Palette.Muted)]);
        var mark = new Border { Width = BarHeight, Margin = new(0, 0, Build.Gap + BarHeight, 0), CornerRadius = new(BarHeight / (1 + 1)) };
        var panel = new DockPanel();
        panel.Children.Add(Build.Docked(Build.Paint(mark, Border.BackgroundProperty, ColorOf(finding.Level)), Dock.Left));
        if (CreateRemedy(finding) is { } remedy)
        {
            remedy.VerticalAlignment = VerticalAlignment.Center;
            remedy.Margin = new(Build.Gap, 0, 0, 0);
            panel.Children.Add(Build.Docked(remedy, Dock.Right));
        }

        panel.Children.Add(texts);
        return panel;
    }

    /// <summary>Creates the button of a remark.</summary>
    /// <param name="finding">Remark.</param>
    /// <returns>The button, or null when nothing can be done here.</returns>
    private Button? CreateRemedy(AdminFinding finding)
    {
        if (finding.Command.Length != 0 && _actions.TitleOf(finding.Command) is { } title)
        {
            return Build.Action(title, title, () => _actions.RunCommand(finding.Command));
        }

        if (finding.Report.Length == 0)
        {
            return null;
        }

        var show = Build.Action("Show", "Show the complete list", () => _actions.ShowReport(finding.Report));
        AutomationProperties.SetName(show, $"Show: {finding.Title}");
        return show;
    }

    /// <summary>Creates the small list. The first column opens a row.</summary>
    /// <param name="table">Rows.</param>
    /// <returns>The list.</returns>
    private Grid CreateTable(AdminTable table)
    {
        var columns = CountOf(table);
        var grid = new Grid();
        grid.RowDefinitions.Add(new(GridLength.Auto));
        for (var column = 0; column < columns; column++)
        {
            var title = Build.Label(table.Columns[column].Title, Palette.Muted);
            grid.ColumnDefinitions.Add(new(WidthOf(table, column)) { MinWidth = MinimumOf(table, column) });
            title.Margin = CellMargin;
            title.HorizontalAlignment = AlignmentOf(table, column);
            ToolTip.SetTip(title, title.Text);
            grid.Children.Add(Build.Placed(title, 0, column));
        }

        for (var index = 0; index < Math.Min(MaximumRows, table.Rows.Length); index++)
        {
            grid.RowDefinitions.Add(new(GridLength.Auto));
            var row = table.Row(index);
            for (var column = 0; column < columns; column++)
            {
                grid.Children.Add(Build.Placed(CreateCell(row, column), index + 1, column));
            }
        }

        return grid;
    }

    /// <summary>Creates a cell of the small list.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Column.</param>
    /// <returns>A link in the first column, otherwise text.</returns>
    private Control CreateCell(AdminRow row, int column)
    {
        var text = TextOf(row, column);
        if (column != 0 || _part.Open is not { } open || !open.IsReady(row))
        {
            var label = Build.Label(text);
            label.Margin = CellMargin;
            label.HorizontalAlignment = AlignmentOf(row.Table, column);
            if (text.Length > ShortText)
            {
                ToolTip.SetTip(label, text);
            }

            return label;
        }

        var button = Build.Action(text, open.Tip, () => _actions.Run(open, row));
        var name = Build.Label(text, Palette.Accent);
        button.Content = name;
        button.Background = Brushes.Transparent;
        button.BorderThickness = default;
        button.Padding = new(0, CellMargin.Top);
        AutomationProperties.SetName(button, $"{open.Title} {text}");
        return button;
    }
}
