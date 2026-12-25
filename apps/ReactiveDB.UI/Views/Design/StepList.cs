// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Shows numbered steps with their SQL.</summary>
internal static class StepList
{
    /// <summary>Space between two steps.</summary>
    private const double StepGap = 12;

    /// <summary>Space inside a mark.</summary>
    private static readonly Thickness MarkPadding = new(6, 1);

    /// <summary>Creates the list. Only visible steps have controls.</summary>
    /// <param name="steps">Ordered steps.</param>
    /// <returns>The list.</returns>
    internal static ItemsControl Create(IReadOnlyList<DesignStep> steps)
    {
        var positions = new int[steps.Count];
        for (var index = 0; index < positions.Length; index++)
        {
            positions[index] = index;
        }

        var list = new ItemsControl
        {
            ItemsSource = positions,
            ItemsPanel = new FuncTemplate<Panel?>(static () => new VirtualizingStackPanel()),
            ItemTemplate = new FuncDataTemplate<int>((index, _) => CreateStep(steps[index], index + 1)),
        };
        AutomationProperties.SetName(list, "Steps");
        return list;
    }

    /// <summary>Creates one step.</summary>
    /// <param name="step">Step.</param>
    /// <param name="number">Its number.</param>
    /// <returns>The view.</returns>
    private static StackPanel CreateStep(DesignStep step, int number)
    {
        var title = Build.Text($"{number}. {step.Summary}");
        title.FontWeight = FontWeight.SemiBold;
        var line = new WrapPanel { ItemSpacing = Build.Gap };
        line.Children.Add(title);
        if (step.LosesData)
        {
            line.Children.Add(CreateMark("Deletes data", Palette.Danger, Palette.OnDanger));
        }

        if (step.RewritesRows)
        {
            line.Children.Add(CreateMark("Goes through every row", Palette.Header, Palette.Text));
        }

        var sql = Build.Paint(
            new SelectableTextBlock { Text = step.Sql, FontFamily = Build.Monospace, FontFeatures = Build.Exact, TextWrapping = TextWrapping.Wrap },
            TextBlock.ForegroundProperty,
            Palette.Muted);
        AutomationProperties.SetName(sql, $"SQL of step {number}");
        var view = new StackPanel { Spacing = Build.Gap, Margin = new(0, 0, 0, StepGap) };
        view.Children.AddRange([line, sql]);
        return view;
    }

    /// <summary>Creates a mark next to the title of a step.</summary>
    /// <param name="text">Text.</param>
    /// <param name="background">Background color.</param>
    /// <param name="foreground">Text color.</param>
    /// <returns>The mark.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Border CreateMark(string text, string background, string foreground) => Build.Paint(
        new Border { Child = Build.Label(text, foreground), Padding = MarkPadding, CornerRadius = new(Build.Gap) },
        Border.BackgroundProperty,
        background);
}
