// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace ReactiveDB.UI.Views;

/// <summary>Lays out single lines. Text in alphabets without shaping rules is placed glyph by glyph, which is much faster than general text layout.</summary>
internal sealed class GridFont
{
    /// <summary>Characters before this one, from Latin to Cyrillic, need no shaping.</summary>
    private const int SimpleCharacters = 0x530;

    /// <summary>First printable character.</summary>
    private const char FirstPrintable = ' ';

    /// <summary>First control character after the basic letters.</summary>
    private const char FirstControl = '\u007f';

    /// <summary>Last control character after the basic letters.</summary>
    private const char LastControl = '\u009f';

    /// <summary>Hyphen that is only visible at the end of a line.</summary>
    private const char SoftHyphen = '\u00ad';

    /// <summary>First mark that joins the letter before it.</summary>
    private const char FirstMark = '\u0300';

    /// <summary>Last mark that joins the letter before it.</summary>
    private const char LastMark = '\u036f';

    /// <summary>Mark for shortened text.</summary>
    private const char Ellipsis = '…';

    /// <summary>Font and weight.</summary>
    private readonly Typeface _typeface;

    /// <summary>Text size.</summary>
    private readonly double _size;

    /// <summary>Font file, or null when the platform has none.</summary>
    private readonly GlyphTypeface? _glyphs;

    /// <summary>Glyph of each simple character. Zero needs general layout.</summary>
    private readonly ushort[] _map = new ushort[SimpleCharacters];

    /// <summary>Width of each simple character.</summary>
    private readonly double[] _advances = new double[SimpleCharacters];

    /// <summary>Width of the widest digit.</summary>
    private readonly double _digit;

    /// <summary>Glyph of the ellipsis.</summary>
    private readonly GlyphInfo _ellipsis;

    /// <summary>Distance from the top to the baseline.</summary>
    private readonly double _baseline;

    /// <summary>Line height.</summary>
    private readonly double _height;

    /// <summary>Initializes a new instance of the <see cref="GridFont"/> class.</summary>
    /// <param name="typeface">Font and weight.</param>
    /// <param name="size">Text size.</param>
    internal GridFont(in Typeface typeface, double size)
    {
        _typeface = typeface;
        _size = size;
        if (!FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphs) || !glyphs.CharacterToGlyphMap.TryGetGlyph(Ellipsis, out var ellipsis))
        {
            return;
        }

        var scale = size / glyphs.Metrics.DesignEmHeight;
        _ = glyphs.TryGetHorizontalGlyphAdvance(ellipsis, out var width);
        _ellipsis = new(ellipsis, 0, width * scale);
        _glyphs = glyphs;
        _baseline = -glyphs.Metrics.Ascent * scale;
        _height = (glyphs.Metrics.Descent - glyphs.Metrics.Ascent) * scale;
        for (var character = FirstPrintable; character < SimpleCharacters; character++)
        {
            if (!IsSimple(character) || !glyphs.CharacterToGlyphMap.TryGetGlyph(character, out var glyph) || !glyphs.TryGetHorizontalGlyphAdvance(glyph, out width))
            {
                continue;
            }

            _map[character] = glyph;
            _advances[character] = width * scale;
            _digit = char.IsAsciiDigit(character) ? Math.Max(_digit, width * scale) : _digit;
        }
    }

    /// <summary>Measures text for the width of a column. Every digit counts as the widest one, because other rows have other digits.</summary>
    /// <param name="text">One line.</param>
    /// <returns>The width.</returns>
    internal double Measure(string text)
    {
        var width = 0.0;
        foreach (var character in text)
        {
            if (character >= SimpleCharacters || _map[character] == 0)
            {
                return Shape(text, double.PositiveInfinity).Width;
            }

            width += char.IsAsciiDigit(character) ? _digit : _advances[character];
        }

        return width;
    }

    /// <summary>Measures text without general layout, so that thousands of names take no time.</summary>
    /// <param name="text">One line.</param>
    /// <returns>The width, which is approximate for characters that need shaping.</returns>
    internal double Estimate(string text)
    {
        var width = 0.0;
        foreach (var character in text)
        {
            width += character < SimpleCharacters && _map[character] != 0 ? _advances[character] : _size;
        }

        return width;
    }

    /// <summary>Lays out text.</summary>
    /// <param name="text">One line.</param>
    /// <param name="width">Available width. Longer text ends with an ellipsis.</param>
    /// <returns>The line.</returns>
    internal GridLine Layout(string text, double width)
    {
        if (_glyphs is not { } typeface || text.Length == 0)
        {
            return new(Shape(text, width));
        }

        var glyphs = new List<GlyphInfo>(text.Length);
        var total = 0.0;
        var fitting = 0;
        var fittingWidth = 0.0;
        foreach (var character in text)
        {
            if (character >= SimpleCharacters || _map[character] == 0)
            {
                return new(Shape(text, width));
            }

            var advance = _advances[character];
            glyphs.Add(new(_map[character], glyphs.Count, advance));
            total += advance;
            if (total + _ellipsis.GlyphAdvance <= width)
            {
                fitting = glyphs.Count;
                fittingWidth = total;
            }
            else if (total > width)
            {
                glyphs.RemoveRange(fitting, glyphs.Count - fitting);
                glyphs.Add(new(_ellipsis.GlyphIndex, fitting, _ellipsis.GlyphAdvance));
                total = fittingWidth + _ellipsis.GlyphAdvance;
                text = $"{text.AsSpan(0, fitting)}{Ellipsis}";
                break;
            }
        }

        return new(new GlyphRun(typeface, _size, text.AsMemory(), glyphs, new Point(0, _baseline)), new(total, _height));
    }

    /// <summary>Reports whether a character is always drawn by its own glyph.</summary>
    /// <param name="character">Printable character.</param>
    /// <returns>Whether it needs no shaping.</returns>
    private static bool IsSimple(char character) => character is not ((>= FirstControl and <= LastControl) or SoftHyphen or (>= FirstMark and <= LastMark));

    /// <summary>Lays out text with every script and font.</summary>
    /// <param name="text">One line.</param>
    /// <param name="width">Available width, or infinity to measure.</param>
    /// <returns>Shaped text.</returns>
    private FormattedText Shape(string text, double width)
    {
        var layout = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _typeface, _size, null) { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        if (double.IsFinite(width))
        {
            layout.MaxTextWidth = Math.Max(1, width);
        }

        return layout;
    }
}
