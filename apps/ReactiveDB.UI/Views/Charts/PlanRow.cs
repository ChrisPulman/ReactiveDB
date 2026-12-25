// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ReactiveDB.UI.Data.Charts.Plans;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Creates the lines of a step.</summary>
internal static class PlanRow
{
    /// <summary>Space for each level of the tree.</summary>
    private const double Indent = 16;

    /// <summary>Deepest level with more space.</summary>
    private const int DeepestIndent = 12;

    /// <summary>Width of the share of time.</summary>
    private const double BarWidth = 72;

    /// <summary>Height of the share of time.</summary>
    private const double BarHeight = 5;

    /// <summary>Space around a row.</summary>
    private const double Space = 4;

    /// <summary>Longest visible condition.</summary>
    private const int DetailLines = 2;

    /// <summary>Creates a row.</summary>
    /// <param name="node">Step.</param>
    /// <param name="depth">Number of steps above it.</param>
    /// <param name="total">Measured time of the query, or null.</param>
    /// <returns>Icon, description, numbers and share of time.</returns>
    internal static Control Create(PlanNode node, int depth, double? total)
    {
        var icon = Build.Icon(Icon(node.Step), Palette.Muted);
        icon.VerticalAlignment = VerticalAlignment.Top;
        var lines = new StackPanel { Spacing = 1 };
        lines.Children.Add(Build.Text(node.Title));
        if (node.Detail is { Length: > 0 } detail)
        {
            var condition = Build.Text(detail, Palette.Muted);
            condition.FontSize = ChartFont.Small;
            condition.FontFamily = node.IsSentence ? condition.FontFamily : Build.Monospace;
            condition.MaxLines = DetailLines;
            condition.TextTrimming = TextTrimming.CharacterEllipsis;
            ToolTip.SetTip(condition, detail);
            lines.Children.Add(condition);
        }

        var facts = PlanText.Facts(node);
        if (facts.Length != 0)
        {
            var numbers = Build.Text(facts, Palette.Muted);
            numbers.FontSize = ChartFont.Small;
            lines.Children.Add(numbers);
        }

        var row = new DockPanel { Margin = new(Math.Min(depth, DeepestIndent) * Indent, Space, 0, Space), HorizontalSpacing = Build.Gap };
        row.Children.Add(Build.Docked(icon, Dock.Left));
        if (Share(node, total) is { } share)
        {
            row.Children.Add(Build.Docked(share, Dock.Right));
        }

        row.Children.Add(lines);
        return row;
    }

    /// <summary>Creates the share of time that a step needs without its inputs.</summary>
    /// <param name="node">Step.</param>
    /// <param name="total">Measured time of the query, or null.</param>
    /// <returns>Text above a bar, or null without a measurement.</returns>
    private static StackPanel? Share(PlanNode node, double? total)
    {
        if (node.OwnMilliseconds is not { } own || total is not > 0)
        {
            return null;
        }

        var share = Math.Min(1, own / total.Value);
        var text = Build.Label($"{Data.Charts.ProfileText.Percent(share)} of the time", Palette.Muted);
        text.FontSize = ChartFont.Small;
        text.HorizontalAlignment = HorizontalAlignment.Right;
        var bar = ShareBar.Create(share, BarHeight);
        bar.Width = BarWidth;
        AutomationProperties.SetAccessibilityView(bar, AccessibilityView.Raw);
        return new() { Spacing = Space, VerticalAlignment = VerticalAlignment.Center, Children = { text, bar } };
    }

    /// <summary>Finds the shape of a step.</summary>
    /// <param name="step">Kind of work.</param>
    /// <returns>The shape.</returns>
    private static Geometry Icon(PlanStep step) => step switch
    {
        PlanStep.Scan => Icons.Table,
        PlanStep.Index => Icons.Index,
        PlanStep.Join => ChartIcons.Join,
        PlanStep.Sort => Icons.Down,
        PlanStep.Group => ChartIcons.Group,
        _ => Icons.Collapsed,
    };
}
