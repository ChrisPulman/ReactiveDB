// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia.Media;
using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Draws lines of equal degrees or units behind the shapes, which show the position and the size without a background map.</summary>
internal static class MapGrid
{
    /// <summary>Smallest distance between two lines in pixels.</summary>
    private const double SmallestGap = 90;

    /// <summary>Space between a line and its text.</summary>
    private const double TextGap = 4;

    /// <summary>Moves a line of one pixel to the middle of the pixel, so that it is sharp.</summary>
    private const double Half = 0.5;

    /// <summary>Base of the distances.</summary>
    private const double Ten = 10;

    /// <summary>Factors that lead to round numbers.</summary>
    private static readonly double[] Factors = [1, 2, 5];

    /// <summary>Draws the lines and their numbers.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="camera">View.</param>
    /// <param name="isEarth">Whether the values are degrees.</param>
    /// <param name="line">Color of the lines.</param>
    /// <param name="text">Color of the numbers.</param>
    /// <param name="size">Text size.</param>
    internal static void Draw(DrawingContext context, in MapCamera camera, bool isEarth, IBrush? line, IBrush? text, double size)
    {
        var (bounds, pen) = (isEarth ? camera.Bounds.OnEarth() : camera.Bounds, new Pen(line));
        var step = Step(SmallestGap / (camera.Scale * camera.Stretch));
        for (var value = Math.Ceiling(bounds.Left / step) * step; value <= bounds.Right; value += step)
        {
            var x = Math.Round(camera.ToScreen(new(value, bounds.Bottom)).X) + Half;
            context.DrawLine(pen, new(x, 0), new(x, camera.Height));
            var label = Label(MapText.Horizontal(Round(value, step), isEarth), text, size);
            context.DrawText(label, new(x + TextGap, camera.Height - label.Height - 1));
        }

        step = Step(SmallestGap / camera.Scale);
        for (var value = Math.Ceiling(bounds.Bottom / step) * step; value <= bounds.Top; value += step)
        {
            var y = Math.Round(camera.ToScreen(new(bounds.Left, value)).Y) + Half;
            context.DrawLine(pen, new(0, y), new(camera.Width, y));
            context.DrawText(Label(MapText.Vertical(Round(value, step), isEarth), text, size), new(TextGap, y));
        }
    }

    /// <summary>Finds the next round distance.</summary>
    /// <param name="smallest">Smallest distance.</param>
    /// <returns>The distance.</returns>
    internal static double Step(double smallest)
    {
        var power = Math.Pow(Ten, Math.Floor(Math.Log10(smallest)));
        foreach (var factor in Factors)
        {
            if (factor * power >= smallest)
            {
                return factor * power;
            }
        }

        return power * Ten;
    }

    /// <summary>Removes the error of repeated additions.</summary>
    /// <param name="value">Value.</param>
    /// <param name="step">Distance of the lines.</param>
    /// <returns>The exact value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static double Round(double value, double step) => Math.Round(value / step) * step;

    /// <summary>Prepares a number.</summary>
    /// <param name="text">Text.</param>
    /// <param name="color">Color.</param>
    /// <param name="size">Text size.</param>
    /// <returns>The drawable text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FormattedText Label(string text, IBrush? color, double size) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, color);
}
