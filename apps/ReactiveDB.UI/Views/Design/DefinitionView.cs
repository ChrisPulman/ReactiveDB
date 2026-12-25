// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Media;

namespace ReactiveDB.UI.Views.Design;

/// <summary>Shows the statement that creates an entry, with buttons to use it.</summary>
internal sealed class DefinitionView : UserControl
{
    /// <summary>Size of the statement.</summary>
    private const double CodeSize = 13;

    /// <summary>Space around the buttons.</summary>
    private static readonly Thickness BarMargin = new(0, 0, 0, 8);

    /// <summary>The statement.</summary>
    private readonly TextBox _text = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = Build.Monospace, FontFeatures = Build.Exact, FontSize = CodeSize };

    /// <summary>Initializes a new instance of the <see cref="DefinitionView"/> class.</summary>
    private DefinitionView() => AutomationProperties.SetName(_text, "Definition");

    /// <summary>Gets or sets the statement.</summary>
    internal string Text
    {
        get => _text.Text ?? string.Empty;
        set => _text.Text = value;
    }

    /// <summary>Creates the view.</summary>
    /// <param name="report">Shows what happened.</param>
    /// <param name="open">Opens the statement in an editor, or null when there is no editor.</param>
    /// <param name="others">Further buttons.</param>
    /// <returns>The view.</returns>
    internal static DefinitionView Create(Action<string> report, Action<string>? open, params Control[] others)
    {
        var view = new DefinitionView();
        var bar = new WrapPanel { Margin = BarMargin };
        bar.Children.Add(Spaced(Build.Action("Copy", "Copy the definition", () => _ = view.CopyAsync(report))));
        if (open is not null)
        {
            bar.Children.Add(Spaced(Build.Action("Open in editor", "Change the definition and run it as a script", () => open(view.Text))));
        }

        foreach (var other in others)
        {
            bar.Children.Add(Spaced(other));
        }

        ScrollViewer.SetHorizontalScrollBarVisibility(view._text, ScrollBarVisibility.Auto);
        var layout = new DockPanel();
        layout.Children.Add(Build.Docked(bar, Dock.Top));
        layout.Children.Add(view._text);
        view.Content = layout;
        return view;
    }

    /// <summary>Moves the focus to the statement.</summary>
    internal void FocusText() => _ = _text.Focus();

    /// <summary>Adds space after a button.</summary>
    /// <param name="control">Button.</param>
    /// <returns>The button.</returns>
    private static Control Spaced(Control control)
    {
        const double gap = 8;
        const double lineGap = 4;
        control.Margin = new(0, 0, gap, lineGap);
        return control;
    }

    /// <summary>Copies the statement.</summary>
    /// <param name="report">Shows what happened.</param>
    /// <returns>Completion of the copy.</returns>
    private async Task CopyAsync(Action<string> report)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        await clipboard.SetTextAsync(Text);
        report("Copied the definition.");
    }
}
