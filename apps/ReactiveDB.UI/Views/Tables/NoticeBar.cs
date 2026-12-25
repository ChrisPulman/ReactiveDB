// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace ReactiveDB.UI.Views.Tables;

/// <summary>Tells something about the rows and offers what to do. It takes no space while there is nothing to tell.</summary>
internal sealed class NoticeBar : Border
{
    /// <summary>Space inside the bar.</summary>
    private static readonly Avalonia.Thickness BarPadding = new(12, 4, 4, 4);

    /// <summary>Text of the message.</summary>
    private readonly TextBlock _text = Build.Text(string.Empty);

    /// <summary>Buttons beside the message.</summary>
    private readonly WrapPanel _actions = new() { ItemSpacing = Build.Gap, LineSpacing = Build.Gap };

    /// <summary>Moves the keyboard on when it was in the bar.</summary>
    private readonly Action _leave;

    /// <summary>Replaces the buttons without taking the keyboard or a click from the user.</summary>
    private readonly Rebuilder _rebuilder;

    /// <summary>Initializes a new instance of the <see cref="NoticeBar"/> class.</summary>
    /// <param name="leave">Moves the keyboard on when it was in the bar.</param>
    private NoticeBar(Action leave)
    {
        _leave = leave;
        _rebuilder = Rebuilder.Create(_actions, leave);
    }

    /// <summary>Gets the displayed message, or an empty string.</summary>
    internal string Text => IsVisible ? _text.Text ?? string.Empty : string.Empty;

    /// <summary>Creates a hidden bar.</summary>
    /// <param name="leave">Moves the keyboard on when it was in the bar.</param>
    /// <returns>The bar.</returns>
    internal static NoticeBar Create(Action leave)
    {
        var bar = new NoticeBar(leave) { IsVisible = false, BorderThickness = new(0, 1), Padding = BarPadding };
        AutomationProperties.SetName(bar, "Notice");
        AutomationProperties.SetLiveSetting(bar._text, AutomationLiveSetting.Polite);
        bar._text.VerticalAlignment = VerticalAlignment.Center;
        var line = new WrapPanel { ItemSpacing = Build.Gap + Build.Gap, LineSpacing = Build.Gap };
        line.Children.AddRange([bar._text, bar._actions]);
        var layout = new DockPanel { HorizontalSpacing = Build.Gap };
        layout.Children.Add(Build.Docked(Build.IconAction(Icons.Close, "Close this notice", bar.Hide), Dock.Right));
        layout.Children.Add(line);
        bar.Child = layout;
        _ = Build.Paint(bar, BackgroundProperty, Palette.Selection);
        return Build.Paint(bar, BorderBrushProperty, Palette.Border);
    }

    /// <summary>Shows a message in place of the present one. The same message can come again, for example when other rows arrive after a failure.</summary>
    /// <param name="text">Message.</param>
    /// <param name="actions">Buttons.</param>
    internal void Show(string text, params ReadOnlySpan<Control> actions)
    {
        _text.Text = text;
        IsVisible = true;
        Control[] shown = [.. actions];
        _rebuilder.Run(() =>
        {
            _actions.Children.Clear();
            _actions.Children.AddRange(shown);
        });
    }

    /// <summary>Removes the message.</summary>
    internal void Hide()
    {
        var isLeft = FocusFinder.IsWithin(this);
        IsVisible = false;
        if (isLeft)
        {
            _leave();
        }
    }
}
