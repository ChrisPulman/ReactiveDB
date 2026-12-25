// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views;

/// <summary>Creates common controls with theme-aware colors.</summary>
internal static class Build
{
    /// <summary>Space between related controls.</summary>
    internal const double Gap = 6;

    /// <summary>Heading level of a section below the title of a dialog or page.</summary>
    internal const int SectionLevel = 2;

    /// <summary>Space between a label and its control.</summary>
    private const double LabelGap = 3;

    /// <summary>Width and height of small icons.</summary>
    private const double IconSize = 16;

    /// <summary>Gets the font used for SQL and values.</summary>
    internal static FontFamily Monospace { get; } = new("Cascadia Code, JetBrains Mono, Consolas, Menlo, DejaVu Sans Mono, Liberation Mono, monospace");

    /// <summary>Gets the font settings that show SQL as it is written, because some fonts draw two characters such as &gt;= as one symbol.</summary>
    internal static FontFeatureCollection Exact { get; } = FontFeatureCollection.Parse("-liga, -calt");

    /// <summary>Binds a brush that changes with the theme.</summary>
    /// <typeparam name="T">Control type.</typeparam>
    /// <param name="control">Target.</param>
    /// <param name="property">Brush property.</param>
    /// <param name="key">Palette key.</param>
    /// <returns>The same control.</returns>
    internal static T Paint<T>(T control, AvaloniaProperty property, string key)
        where T : AvaloniaObject
    {
        control[!property] = new DynamicResourceExtension(key);
        return control;
    }

    /// <summary>Creates text.</summary>
    /// <param name="text">Content.</param>
    /// <param name="key">Palette key.</param>
    /// <returns>The text block.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TextBlock Label(string text, string key = Palette.Text) => Paint(
        new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
        TextBlock.ForegroundProperty,
        key);

    /// <summary>Creates text that wraps instead of being cut off.</summary>
    /// <param name="text">Content.</param>
    /// <param name="key">Palette key.</param>
    /// <returns>The text block.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static TextBlock Text(string text, string key = Palette.Text) => Paint(
        new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
        TextBlock.ForegroundProperty,
        key);

    /// <summary>Creates an icon.</summary>
    /// <param name="geometry">Shape.</param>
    /// <param name="key">Palette key.</param>
    /// <returns>The icon.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Glyph Icon(Geometry geometry, string key = Palette.Text) => Paint(
        new Glyph(geometry) { Width = IconSize, Height = IconSize, VerticalAlignment = VerticalAlignment.Center },
        Glyph.FillProperty,
        key);

    /// <summary>Creates a text button.</summary>
    /// <param name="text">Action name.</param>
    /// <param name="tip">Tooltip, including any shortcut.</param>
    /// <param name="click">Action.</param>
    /// <returns>The button.</returns>
    internal static Button Action(string text, string tip, Action click)
    {
        var button = new Button { Content = text, VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(button, Gestures.Local(tip));
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Writes a text with a name for a button, a check box or a menu, where one underscore marks an access key and is not shown.</summary>
    /// <param name="text">Text, such as "Delete order_lines".</param>
    /// <returns>The text that shows every underscore.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Shown(string text) => text.Replace("_", "__", StringComparison.Ordinal);

    /// <summary>Marks the button that a dialog or page is about.</summary>
    /// <param name="button">Primary button.</param>
    /// <param name="danger">Whether the action destroys something.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Emphasize(Button button, bool danger = false) => button.Classes.Add(danger ? AppStyles.Danger : AppStyles.Accent);

    /// <summary>Creates a borderless icon button with an accessible name.</summary>
    /// <param name="geometry">Shape.</param>
    /// <param name="name">Accessible name and tooltip.</param>
    /// <param name="click">Action.</param>
    /// <returns>The button.</returns>
    internal static Button IconAction(Geometry geometry, string name, Action click)
    {
        var button = Action(name, name, click);
        button.Content = Icon(geometry, Palette.Muted);
        button.Background = Brushes.Transparent;
        button.BorderThickness = default;
        button.Padding = new(Gap);
        AutomationProperties.SetName(button, name);
        return button;
    }

    /// <summary>Creates a menu command.</summary>
    /// <param name="text">Action name.</param>
    /// <param name="click">Action.</param>
    /// <param name="enabled">Whether the action applies.</param>
    /// <returns>The menu item.</returns>
    internal static MenuItem Command(string text, Action click, bool enabled = true)
    {
        var item = new MenuItem { Header = text, IsEnabled = enabled };
        item.Click += (_, _) => click();
        return item;
    }

    /// <summary>Lays out controls in a horizontal line.</summary>
    /// <param name="children">Controls.</param>
    /// <returns>The panel.</returns>
    internal static StackPanel Row(params Control[] children)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gap };
        panel.Children.AddRange(children);
        return panel;
    }

    /// <summary>Lays out a form label above its control.</summary>
    /// <param name="text">Label.</param>
    /// <param name="control">Input.</param>
    /// <returns>The panel.</returns>
    internal static StackPanel Field(string text, Control control)
    {
        var panel = new StackPanel { Spacing = LabelGap };
        panel.Children.Add(Label(text, Palette.Muted));
        panel.Children.Add(control);
        AutomationProperties.SetName(control, text);
        return panel;
    }

    /// <summary>Docks a control.</summary>
    /// <typeparam name="T">Control type.</typeparam>
    /// <param name="control">Child of a <see cref="DockPanel"/>.</param>
    /// <param name="dock">Edge.</param>
    /// <returns>The same control.</returns>
    internal static T Docked<T>(T control, Dock dock)
        where T : Control
    {
        DockPanel.SetDock(control, dock);
        return control;
    }

    /// <summary>Shows the tooltip above a control at the lower edge of the window, where it would otherwise cover the control.</summary>
    /// <typeparam name="T">Control type.</typeparam>
    /// <param name="control">Control.</param>
    /// <returns>The same control.</returns>
    internal static T TipAbove<T>(T control)
        where T : Control
    {
        ToolTip.SetPlacement(control, PlacementMode.Top);

        // The usual distance is meant for a tooltip below the pointer, and would move this one down over the control.
        ToolTip.SetVerticalOffset(control, -Gap);
        return control;
    }

    /// <summary>Places a control in a grid.</summary>
    /// <typeparam name="T">Control type.</typeparam>
    /// <param name="control">Child of a <see cref="Grid"/>.</param>
    /// <param name="row">Zero-based row.</param>
    /// <param name="column">Zero-based column.</param>
    /// <returns>The same control.</returns>
    internal static T Placed<T>(T control, int row, int column)
        where T : Control
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        return control;
    }
}
