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

    /// <summary>Text on a destructive action.</summary>
    internal const string OnDanger = "RxOnDanger";

    /// <summary>Outline of buttons and inputs.</summary>
    internal const string Border = "RxBorder";

    /// <summary>Overlay behind dialogs.</summary>
    internal const string Scrim = "RxScrim";

    /// <summary>Bar beside a changed value.</summary>
    internal const string Changed = "RxChanged";

    /// <summary>Bar beside a new row.</summary>
    internal const string Added = "RxAdded";

    /// <summary>Smallest value of a heat map.</summary>
    internal const string HeatLow = "RxHeatLow";

    /// <summary>Largest value of a heat map.</summary>
    internal const string HeatHigh = "RxHeatHigh";

    /// <summary>Keywords in SQL.</summary>
    internal const string Keyword = "RxKeyword";

    /// <summary>Function names in SQL.</summary>
    internal const string Function = "RxFunction";

    /// <summary>Data types in SQL.</summary>
    internal const string Type = "RxType";

    /// <summary>Numbers in SQL.</summary>
    internal const string Number = "RxNumber";

    /// <summary>Quoted text in SQL.</summary>
    internal const string Quoted = "RxQuoted";

    /// <summary>Parameters in SQL.</summary>
    internal const string Parameter = "RxParameter";

    /// <summary>Background of found text.</summary>
    internal const string Match = "RxMatch";

    /// <summary>White of surfaces and of text on strong colors.</summary>
    private const string White = "#FFFFFF";

    /// <summary>Fluent control resources and the palette entries that replace them.</summary>
    private static readonly (string Control, string Key)[] ControlKeys =
    [
        ("ButtonBackground", Header),
        ("ButtonBackgroundPointerOver", Line),
        ("ButtonBackgroundDisabled", Header),
        ("ButtonBorderBrush", Border),
        ("ButtonBorderBrushPointerOver", Border),
        ("ButtonBorderBrushPressed", Border),
        ("ButtonBorderBrushDisabled", Line),
        ("ToggleButtonBorderBrush", Border),
        ("ToggleButtonBorderBrushPointerOver", Border),
        ("ComboBoxBorderBrush", Border),
        ("ComboBoxBackground", Surface),
        ("ComboBoxBackgroundPointerOver", Surface),
        ("ComboBoxPlaceHolderForeground", Muted),
        ("ComboBoxPlaceHolderForegroundFocusedPressed", Muted),
        ("TextControlPlaceholderForeground", Muted),
        ("TextControlPlaceholderForegroundPointerOver", Muted),
        ("TextControlPlaceholderForegroundFocused", Muted),
        ("TextControlBorderBrush", Border),
        ("TextControlBackground", Surface),
        ("TextControlBackgroundPointerOver", Surface),
        ("TextControlBackgroundFocused", Surface),
        ("TextControlSelectionHighlightColor", Selection),
        ("ToggleButtonBackground", Header),
        ("ToggleButtonBackgroundPointerOver", Line),
        ("ToggleButtonBackgroundChecked", Accent),
        ("ToggleButtonBackgroundCheckedPointerOver", Accent),
        ("ToggleButtonForegroundChecked", OnAccent),
        ("ToggleButtonForegroundCheckedPointerOver", OnAccent),
        ("ToggleButtonForegroundCheckedPressed", OnAccent),
        ("AccentButtonForeground", OnAccent),
        ("AccentButtonForegroundPointerOver", OnAccent),
        ("AccentButtonForegroundPressed", OnAccent),
        ("CheckBoxCheckBackgroundFillChecked", Accent),
        ("CheckBoxCheckBackgroundFillCheckedPointerOver", Accent),
        ("CheckBoxCheckBackgroundFillCheckedPressed", Accent),
        ("CheckBoxCheckGlyphForegroundChecked", OnAccent),
        ("CheckBoxCheckGlyphForegroundCheckedPointerOver", OnAccent),
        ("CheckBoxCheckGlyphForegroundCheckedPressed", OnAccent),
        ("SystemControlBackgroundChromeMediumLowBrush", Surface),
        ("SystemControlHighlightListAccentLowBrush", Selection),
        ("SystemControlHighlightListAccentMediumBrush", Selection),
        ("SystemControlHighlightListAccentHighBrush", Selection),
    ];

    /// <summary>Colors of charts on a light surface.</summary>
    private static readonly (string Key, string Color)[] LightCharts =
    [
        (HeatLow, "#D5E4FB"),
        (HeatHigh, "#123C86"),
        ("RxSeries1", "#266FEA"),
        ("RxSeries2", "#DE5608"),
        ("RxSeries3", "#0C947B"),
        ("RxSeries4", "#825B0C"),
        ("RxSeries5", "#E74D94"),
        ("RxSeries6", "#44900C"),
        ("RxSeries7", "#6D41CA"),
        ("RxSeries8", "#F7535B"),
    ];

    /// <summary>Colors of charts on a dark surface.</summary>
    private static readonly (string Key, string Color)[] DarkCharts =
    [
        (HeatLow, "#1B2B4B"),
        (HeatHigh, "#A9CBFF"),
        ("RxSeries1", "#81ADFC"),
        ("RxSeries2", "#F3591D"),
        ("RxSeries3", "#0ED1AD"),
        ("RxSeries4", "#F5A602"),
        ("RxSeries5", "#E84E96"),
        ("RxSeries6", "#6AE76A"),
        ("RxSeries7", "#776DF7"),
        ("RxSeries8", "#FD8B80"),
    ];

    /// <summary>Gets the colors of chart series. Neighbors stay distinguishable without red-green vision, and every color has a contrast of at least 3:1.</summary>
    internal static string[] Series { get; } = ["RxSeries1", "RxSeries2", "RxSeries3", "RxSeries4", "RxSeries5", "RxSeries6", "RxSeries7", "RxSeries8"];

    /// <summary>Gets the light accent.</summary>
    internal static Color LightAccent { get; } = Color.Parse("#6A3BE4");

    /// <summary>Gets the dark accent.</summary>
    internal static Color DarkAccent { get; } = Color.Parse("#B49BFF");

    /// <summary>Creates resources that follow the active theme variant.</summary>
    /// <returns>The theme dictionaries.</returns>
    internal static ResourceDictionary Create() => new()
    {
        // Hints in empty inputs keep the contrast of their color.
        ["TextControlPlaceholderOpacity"] = 1D,
        ThemeDictionaries =
        {
            [ThemeVariant.Light] = Theme(
                LightCharts,
                (Chrome, "#F3F5F8"),
                (Surface, White),
                (Stripe, "#F8FAFC"),
                (Header, "#EDF0F5"),
                (Line, "#D8DEE7"),
                (Text, "#17202E"),
                (Muted, "#525E70"),
                (Accent, LightAccent.ToString()),
                (OnAccent, White),
                (Selection, "#DDD6FB"),
                (Danger, "#B3261E"),
                (Changed, "#9A6700"),
                (Added, "#1A7F37"),
                (OnDanger, White),
                (Border, "#7F8998"),
                (Keyword, "#0B4FB3"),
                (Function, "#7A3E00"),
                (Type, "#00695C"),
                (Number, "#9A3412"),
                (Quoted, "#08642B"),
                (Parameter, "#A3005F"),
                (Match, "#FFE58A"),
                (Scrim, "#66101828")),
            [ThemeVariant.Dark] = Theme(
                DarkCharts,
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
                (Changed, "#D29922"),
                (Added, "#3FB950"),
                (OnDanger, "#3A0905"),
                (Border, "#677384"),
                (Keyword, "#8AB4FF"),
                (Function, "#E5C07B"),
                (Type, "#5FD7C4"),
                (Number, "#FFA274"),
                (Quoted, "#8CD98C"),
                (Parameter, "#FF8AC4"),
                (Match, "#453A00"),
                (Scrim, "#99000000")),
        },
    };

    /// <summary>Creates one theme.</summary>
    /// <param name="charts">Keys and colors of charts.</param>
    /// <param name="colors">Keys and colors.</param>
    /// <returns>Immutable brushes.</returns>
    private static ResourceDictionary Theme((string Key, string Color)[] charts, params ReadOnlySpan<(string Key, string Color)> colors)
    {
        var theme = new ResourceDictionary();
        foreach (var (key, color) in charts)
        {
            theme.Add(key, Brush.Parse(color));
        }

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
