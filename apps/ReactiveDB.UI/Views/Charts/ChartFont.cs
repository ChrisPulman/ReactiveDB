// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Measures and shortens the text of charts.</summary>
internal static class ChartFont
{
    /// <summary>Size of the text beside an axis and in a legend.</summary>
    internal const double Small = 11;

    /// <summary>Height of a line of small text.</summary>
    internal const double Line = 13.5;

    /// <summary>Size of the text in a tooltip.</summary>
    internal const double Normal = 12;

    /// <summary>Width used to estimate how many characters fit.</summary>
    private const string Sample = "n";

    /// <summary>Creates text that can be drawn.</summary>
    /// <param name="text">Text.</param>
    /// <param name="size">Text size.</param>
    /// <param name="isStrong">Whether the text is emphasized.</param>
    /// <param name="brush">Text color, or null to measure only.</param>
    /// <returns>The arranged text.</returns>
    internal static FormattedText Create(string text, double size, bool isStrong, IBrush? brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new(FontFamily.Default, FontStyle.Normal, isStrong ? FontWeight.SemiBold : FontWeight.Normal), size, brush);

    /// <summary>Measures one line of text.</summary>
    /// <param name="text">Text.</param>
    /// <param name="size">Text size.</param>
    /// <param name="isStrong">Whether the text is emphasized.</param>
    /// <returns>Width and height.</returns>
    internal static Size Measure(string text, double size, bool isStrong = false)
    {
        var formatted = Create(text, size, isStrong, null);
        return new(formatted.WidthIncludingTrailingWhitespace, formatted.Height);
    }

    /// <summary>Shortens text to a width.</summary>
    /// <param name="text">Text.</param>
    /// <param name="width">Available width.</param>
    /// <param name="size">Text size.</param>
    /// <returns>The text, or its beginning with an ellipsis.</returns>
    internal static string Fit(string text, double width, double size)
    {
        if (Measure(text, size).Width <= width)
        {
            return text;
        }

        var length = Math.Min(text.Length, (int)(width / Measure(Sample, size).Width) + 1);
        while (length > 0 && Measure($"{text.AsSpan(0, length)}…", size).Width > width)
        {
            length--;
        }

        return length == 0 ? string.Empty : $"{text.AsSpan(0, length).TrimEnd()}…";
    }
}
