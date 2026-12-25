// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveDB.UI.Data.Editing;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>Counts the changes that are not saved, offers what to do with them and explains the mistake in the current cell.</summary>
internal sealed class EditBar : Border
{
    /// <summary>Space inside the bar.</summary>
    private static readonly Avalonia.Thickness BarPadding = new(12, 6, 8, 6);

    /// <summary>Numbers of changes.</summary>
    private readonly TextBlock _summary = Build.Text(string.Empty);

    /// <summary>What to correct in the current cell.</summary>
    private readonly TextBlock _error = Build.Text(string.Empty, Palette.Danger);

    /// <summary>Goes to the first value that cannot be saved.</summary>
    private Button? _problem;

    /// <summary>Gets the numbers of changes as text.</summary>
    internal string Text => _summary.Text ?? string.Empty;

    /// <summary>Gets what to correct in the current cell, or an empty string.</summary>
    internal string Error => _error.IsVisible ? _error.Text ?? string.Empty : string.Empty;

    /// <summary>Creates a hidden bar.</summary>
    /// <param name="buttons">Actions for the changes.</param>
    /// <param name="showProblem">Goes to the first value that cannot be saved.</param>
    /// <returns>The bar.</returns>
    internal static EditBar Create(IReadOnlyList<Button> buttons, Action showProblem)
    {
        var bar = new EditBar { IsVisible = false, BorderThickness = new(0, 1, 0, 0), Padding = BarPadding };
        AutomationProperties.SetName(bar, "Changes that are not saved");
        AutomationProperties.SetLiveSetting(bar._summary, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(bar._error, AutomationLiveSetting.Polite);
        bar._error.IsVisible = false;
        bar._summary.VerticalAlignment = VerticalAlignment.Center;
        bar._problem = Build.TipAbove(Build.Action(string.Empty, "Go to the first value that cannot be saved", showProblem));
        bar._problem.IsVisible = false;
        var line = new WrapPanel { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };
        foreach (var button in buttons)
        {
            line.Children.Add(Build.TipAbove(button));
        }

        line.Children.AddRange([bar._summary, bar._problem]);
        var layout = new StackPanel { Spacing = Build.Gap };
        layout.Children.AddRange([bar._error, line]);
        bar.Child = layout;
        _ = Build.Paint(bar, BackgroundProperty, Palette.Chrome);
        return Build.Paint(bar, BorderBrushProperty, Palette.Border);
    }

    /// <summary>Shows the numbers of changes.</summary>
    /// <param name="summary">Changes.</param>
    internal void Show(EditSummary summary)
    {
        IsVisible = summary.Total != 0;
        var parts = new List<string>();
        Add(summary.Added, "new");
        Add(summary.Changed, "changed");
        Add(summary.Deleted, "to delete");
        _summary.Text = $"{StatusText.Count(summary.Total, "unsaved row")}: {string.Join(", ", parts)}";
        _problem!.IsVisible = summary.Invalid != 0;
        _problem.Content = $"{StatusText.Count(summary.Invalid, "row")} to correct";

        void Add(int count, string kind)
        {
            if (count != 0)
            {
                parts.Add($"{count:N0} {kind}");
            }
        }
    }

    /// <summary>Explains the mistake in the current cell.</summary>
    /// <param name="error">Message, or null.</param>
    internal void ShowError(string? error)
    {
        _error.Text = error;
        _error.IsVisible = error is not null;
    }
}
