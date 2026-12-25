// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Colors of a chart in one theme.</summary>
/// <param name="Surface">Background.</param>
/// <param name="Text">Primary text.</param>
/// <param name="Muted">Text beside axes.</param>
/// <param name="Grid">Lines behind the marks.</param>
/// <param name="Axis">Line of the value zero.</param>
/// <param name="Accent">Selected mark.</param>
/// <param name="Low">Smallest value of a heat map.</param>
/// <param name="High">Largest value of a heat map.</param>
/// <param name="Series">Colors of the series.</param>
internal sealed record ChartTheme(Color Surface, Color Text, Color Muted, Color Grid, Color Axis, Color Accent, Color Low, Color High, Color[] Series)
{
    /// <summary>Reads the colors of a theme.</summary>
    /// <param name="variant">Light or dark theme.</param>
    /// <returns>The colors.</returns>
    internal static ChartTheme For(ThemeVariant variant) => new(
        Find(Palette.Surface, variant),
        Find(Palette.Text, variant),
        Find(Palette.Muted, variant),
        Find(Palette.Line, variant),
        Find(Palette.Border, variant),
        Find(Palette.Accent, variant),
        Find(Palette.HeatLow, variant),
        Find(Palette.HeatHigh, variant),
        Array.ConvertAll(Palette.Series, key => Find(key, variant)));

    /// <summary>Makes a color transparent.</summary>
    /// <param name="color">Color.</param>
    /// <param name="opacity">Share between zero and one.</param>
    /// <returns>The transparent color.</returns>
    internal static Color Fade(Color color, double opacity) => new((byte)(opacity * byte.MaxValue), color.R, color.G, color.B);

    /// <summary>Returns the color of a series.</summary>
    /// <param name="index">Position of the series.</param>
    /// <returns>The color.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Color Of(int index) => Series[index % Series.Length];

    /// <summary>Returns the color of a value in a heat map.</summary>
    /// <param name="share">Position between the smallest and the largest value.</param>
    /// <returns>A color of one hue.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Color Heat(double share) => Color.FromRgb(Mix(Low.R, High.R, share), Mix(Low.G, High.G, share), Mix(Low.B, High.B, share));

    /// <summary>Mixes two color parts.</summary>
    /// <param name="low">First part.</param>
    /// <param name="high">Second part.</param>
    /// <param name="share">Share of the second part.</param>
    /// <returns>The mixed part.</returns>
    private static byte Mix(byte low, byte high, double share) => (byte)Math.Round(low + ((high - low) * Math.Clamp(share, 0, 1)));

    /// <summary>Finds a color of the application.</summary>
    /// <param name="key">Palette key.</param>
    /// <param name="variant">Theme.</param>
    /// <returns>The color, or gray when the application has no such resource.</returns>
    private static Color Find(string key, ThemeVariant variant) =>
        Application.Current is { } application && application.TryGetResource(key, variant, out var value) && value is ISolidColorBrush brush ? brush.Color : Colors.Gray;
}
