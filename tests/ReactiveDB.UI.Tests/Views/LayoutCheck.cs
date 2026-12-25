// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Finds controls that are cut off, that cover each other or whose text does not fit.</summary>
internal static class LayoutCheck
{
    /// <summary>Accepted rounding of positions.</summary>
    private const double Tolerance = 1;

    /// <summary>Describes every problem below a control.</summary>
    /// <param name="root">Search root, which must fill the visible area.</param>
    /// <returns>Descriptions, empty for a correct layout.</returns>
    internal static List<string> Problems(Control root)
    {
        root.UpdateLayout();
        var problems = new List<string>();
        var seen = new List<(Control Control, Visual Area, Rect Bounds)>();
        foreach (var visual in root.GetVisualDescendants())
        {
            if (visual is not Control { IsEffectivelyVisible: true } control || !IsContent(control))
            {
                continue;
            }

            // Content of a scroll viewer can be larger than the window, but not larger than the scrolled area.
            var area = control.FindAncestorOfType<ScrollContentPresenter>()?.Child ?? root;
            var bounds = new Rect(control.TranslatePoint(default, area) ?? default, control.Bounds.Size);
            if (!new Rect(area.Bounds.Size).Inflate(Tolerance).Contains(bounds))
            {
                problems.Add($"{Describe(control)} at {bounds} is outside {area.Bounds.Size}");
            }

            if (control is TextBlock text)
            {
                CheckText(text, problems);
                continue;
            }

            CheckOverlap(control, area, in bounds, seen, problems);
            seen.Add((control, area, bounds));
        }

        return problems;
    }

    /// <summary>Reports controls of the same area that cover each other.</summary>
    /// <param name="control">Control.</param>
    /// <param name="area">Scrolled area or window.</param>
    /// <param name="bounds">Position in the area.</param>
    /// <param name="seen">Earlier controls.</param>
    /// <param name="problems">Receives problems.</param>
    private static void CheckOverlap(Control control, Visual area, in Rect bounds, List<(Control Control, Visual Area, Rect Bounds)> seen, List<string> problems)
    {
        foreach (var (other, otherArea, otherBounds) in seen)
        {
            var shared = bounds.Intersect(otherBounds);
            if (ReferenceEquals(area, otherArea) && !other.IsVisualAncestorOf(control) && shared.Width > Tolerance && shared.Height > Tolerance)
            {
                problems.Add($"{Describe(control)} at {bounds} covers {Describe(other)} at {otherBounds}");
            }
        }
    }

    /// <summary>Selects controls that the user reads or operates. Virtual rows and the parts of other controls are left out.</summary>
    /// <param name="control">Control.</param>
    /// <returns>Whether the control is checked.</returns>
    private static bool IsContent(Control control) =>
        IsChecked(control)
        && control.TemplatedParent is null or ContentPresenter
        && control.FindAncestorOfType<ScrollBar>() is null
        && control.FindAncestorOfType<ListBox>() is null;

    /// <summary>Selects the types of controls that are checked.</summary>
    /// <param name="control">Control.</param>
    /// <returns>Whether its type is checked.</returns>
    private static bool IsChecked(Control control) => control is Button or TextBox or ComboBox or ToggleSwitch or TextBlock or GridSplitter or TabStripItem;

    /// <summary>Reports text that needs more space than it has.</summary>
    /// <param name="text">Text.</param>
    /// <param name="problems">Receives a problem.</param>
    private static void CheckText(TextBlock text, List<string> problems)
    {
        if (text.TextTrimming == TextTrimming.None && text.TextWrapping == TextWrapping.NoWrap && text.TextLayout.Width > text.Bounds.Width + Tolerance)
        {
            problems.Add($"{Describe(text)} needs {text.TextLayout.Width} of {text.Bounds.Width}");
        }

        if (text.TextLayout.Height > text.Bounds.Height + text.Padding.Top + text.Padding.Bottom + Tolerance)
        {
            problems.Add($"{Describe(text)} needs the height {text.TextLayout.Height} of {text.Bounds.Height}");
        }
    }

    /// <summary>Names a control in a message.</summary>
    /// <param name="control">Control.</param>
    /// <returns>Type and text.</returns>
    private static string Describe(Control control) => control switch
    {
        TextBlock text => $"text \"{text.Text ?? text.Inlines?.Text}\"",
        Button button => $"button \"{Interface.NameOf(button)}\"",
        _ => $"{control.GetType().Name} \"{Avalonia.Automation.AutomationProperties.GetName(control)}\"",
    };
}
