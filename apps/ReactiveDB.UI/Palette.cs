// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace ReactiveDB.UI;

/// <summary>Colors that differ between the light and dark themes. Controls bind to these keys, so a theme change repaints them at once.</summary>
internal static class Palette
{
    /// <summary>Window and toolbar background.</summary>
    internal const string Chrome = "RxChrome";

    /// <summary>Editor and grid background.</summary>
    internal const string Surface = "RxSurface";

    /// <summary>Alternating grid row.</summary>
    internal const string Stripe = "RxStripe";

    /// <summary>Grid header.</summary>
    internal const string Header = "RxHeader";

    /// <summary>Divider lines.</summary>
    internal const string Line = "RxLine";

    /// <summary>Primary text.</summary>
    internal const string Text = "RxText";

    /// <summary>Secondary text.</summary>
    internal const string Muted = "RxMuted";

    /// <summary>Primary action and focus.</summary>
    internal const string Accent = "RxAccent";

    /// <summary>Text on the primary action.</summary>
    internal const string OnAccent = "RxOnAccent";

    /// <summary>Selected cells.</summary>
    internal const string Selection = "RxSelection";

    /// <summary>Error text.</summary>
    internal const string Danger = "RxDanger";

    /// <summary>Overlay behind dialogs.</summary>
    internal const string Scrim = "RxScrim";

    /// <summary>Fluent control resources and the palette entries that replace them.</summary>
    private static readonly (string Control, string Key)[] ControlKeys =
    [
        ("ButtonBackground", Header),
        ("ButtonBackgroundPointerOver", Line),
        ("ButtonBackgroundDisabled", Header),
        ("TextControlBackground", Surface),
        ("TextControlBackgroundPointerOver", Surface),
        ("TextControlBackgroundFocused", Surface),
        ("ToggleButtonBackground", Header),
        ("ToggleButtonBackgroundPointerOver", Line),
        ("ToggleButtonBackgroundChecked", Accent),
        ("ToggleButtonBackgroundCheckedPointerOver", Accent),
        ("AccentButtonForeground", OnAccent),
        ("AccentButtonForegroundPointerOver", OnAccent),
        ("AccentButtonForegroundPressed", OnAccent),
        ("SystemControlHighlightListAccentLowBrush", Selection),
        ("SystemControlHighlightListAccentMediumBrush", Selection),
        ("SystemControlHighlightListAccentHighBrush", Selection),
    ];

    /// <summary>Gets the light accent.</summary>
    internal static Color LightAccent { get; } = Color.Parse("#6A3BE4");

    /// <summary>Gets the dark accent.</summary>
    internal static Color DarkAccent { get; } = Color.Parse("#B49BFF");

    /// <summary>Creates resources that follow the active theme variant.</summary>
    /// <returns>The theme dictionaries.</returns>
    internal static ResourceDictionary Create() => new()
    {
        ThemeDictionaries =
        {
            [ThemeVariant.Light] = Theme(
                (Chrome, "#F3F5F8"),
                (Surface, "#FFFFFF"),
                (Stripe, "#F8FAFC"),
                (Header, "#EDF0F5"),
                (Line, "#D8DEE7"),
                (Text, "#17202E"),
                (Muted, "#5B687A"),
                (Accent, LightAccent.ToString()),
                (OnAccent, "#FFFFFF"),
                (Selection, "#DDD6FB"),
                (Danger, "#B3261E"),
                (Scrim, "#66101828")),
            [ThemeVariant.Dark] = Theme(
                (Chrome, "#151A23"),
                (Surface, "#0F131A"),
                (Stripe, "#131822"),
                (Header, "#1C232F"),
                (Line, "#2C3543"),
                (Text, "#E6EAF1"),
                (Muted, "#9AA6B8"),
                (Accent, DarkAccent.ToString()),
                (OnAccent, "#140B3A"),
                (Selection, "#3A3170"),
                (Danger, "#FF8A80"),
                (Scrim, "#99000000")),
        },
    };

    /// <summary>Creates one theme.</summary>
    /// <param name="colors">Keys and colors.</param>
    /// <returns>Immutable brushes.</returns>
    private static ResourceDictionary Theme(params ReadOnlySpan<(string Key, string Color)> colors)
    {
        var theme = new ResourceDictionary();
        foreach (var (key, color) in colors)
        {
            theme.Add(key, Brush.Parse(color));
        }

        foreach (var (control, key) in ControlKeys)
        {
            theme.Add(control, theme[key]);
        }

        return theme;
    }
}
