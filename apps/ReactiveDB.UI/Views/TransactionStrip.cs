// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace ReactiveDB.UI.Views;

/// <summary>Tells that an editor has an open transaction and ends it.</summary>
internal sealed class TransactionStrip
{
    /// <summary>Space around the text and buttons.</summary>
    private static readonly Thickness StripMargin = new(8, 5);

    /// <summary>Colored edge that marks unsaved changes, as in the grid.</summary>
    private static readonly Thickness MarkSize = new(4, 0, 0, 0);

    /// <summary>State of the transaction.</summary>
    private readonly TextBlock _text = Build.Label(string.Empty);

    /// <summary>Keeps the changes.</summary>
    private readonly Button _commit;

    /// <summary>Initializes a new instance of the <see cref="TransactionStrip"/> class, which is hidden.</summary>
    /// <param name="end">Runs the statement that ends the transaction.</param>
    internal TransactionStrip(Action<string> end)
    {
        _text.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        _text.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        _commit = Build.Action("Commit", "Keep every change of the open transaction", () => end("COMMIT"));
        var rollback = Build.Action("Roll back", "Undo every change of the open transaction", () => end("ROLLBACK"));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Build.Gap, Children = { _commit, rollback } };
        var row = new DockPanel { Margin = StripMargin, HorizontalSpacing = Build.Gap };
        row.Children.Add(Build.Docked(buttons, Dock.Right));
        row.Children.Add(_text);
        View = Build.Paint(new Border { Child = row, IsVisible = false, BorderThickness = MarkSize }, Border.BackgroundProperty, Palette.Header);
        _ = Build.Paint(View, Border.BorderBrushProperty, Palette.Changed);
    }

    /// <summary>Gets the strip.</summary>
    internal Border View { get; }

    /// <summary>Shows the state of the transaction.</summary>
    /// <param name="isOpen">Whether a transaction is open.</param>
    /// <param name="isBroken">Whether the server accepts nothing but its end.</param>
    internal void Show(bool isOpen, bool isBroken = false)
    {
        _text.Text = isBroken
            ? "A statement of the open transaction failed. The transaction can only be undone."
            : "A transaction is open. Its changes are not saved yet, and others may have to wait for its end.";
        _commit.IsVisible = !isBroken;
        View.IsVisible = isOpen;
    }
}
