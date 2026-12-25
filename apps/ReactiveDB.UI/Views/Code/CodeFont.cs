// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Measures and places the characters of an editor. Letters without shaping rules get their glyph directly, so long texts need no layout.</summary>
internal sealed class CodeFont
{
    /// <summary>Characters before this one, from Latin to Cyrillic, need no shaping.</summary>
    private const int SimpleCharacters = 0x530;

    /// <summary>First printable character.</summary>
    private const char FirstPrintable = ' ';

    /// <summary>First mark that joins the letter before it.</summary>
    private const char FirstMark = '\u0300';

    /// <summary>Last mark that joins the letter before it.</summary>
    private const char LastMark = '\u036f';

    /// <summary>Hyphen that is only visible at the end of a line.</summary>
    private const char SoftHyphen = '\u00ad';

    /// <summary>First character that is usually twice as wide as a letter.</summary>
    private const char FirstWide = '\u1100';

    /// <summary>Largest difference between equal widths.</summary>
    private const double Tolerance = 0.01;

    /// <summary>Line height relative to the height of the letters.</summary>
    private const double LineShare = 1.2;

    /// <summary>Font file, or null when the platform has none.</summary>
    private readonly GlyphTypeface? _glyphs;

    /// <summary>Glyph of each simple character. Zero needs general layout.</summary>
    private readonly ushort[] _map = new ushort[SimpleCharacters];

    /// <summary>Width of each simple character.</summary>
    private readonly double[] _advances = new double[SimpleCharacters];

    /// <summary>Whether every simple character has the same width.</summary>
    private readonly bool _isUniform = true;

    /// <summary>Initializes a new instance of the <see cref="CodeFont"/> class.</summary>
    /// <param name="typeface">Font and weight.</param>
    /// <param name="size">Text size.</param>
    internal CodeFont(in Typeface typeface, double size)
    {
        Typeface = typeface;
        Size = size;
        Cell = size / (1 + 1);
        Baseline = size;
        LineHeight = Math.Ceiling(size * LineShare * LineShare);
        if (!FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphs) || !glyphs.CharacterToGlyphMap.TryGetGlyph('0', out var zero))
        {
            return;
        }

        _glyphs = glyphs;
        var scale = size / glyphs.Metrics.DesignEmHeight;
        _ = glyphs.TryGetHorizontalGlyphAdvance(zero, out var width);
        Cell = width * scale;
        var height = (glyphs.Metrics.Descent - glyphs.Metrics.Ascent) * scale;
        LineHeight = Math.Ceiling(height * LineShare);
        Baseline = Math.Round((LineHeight - height) / (1 + 1)) - (glyphs.Metrics.Ascent * scale);
        for (var character = FirstPrintable; character < SimpleCharacters; character++)
        {
            var isShaped = char.IsControl(character) || character is SoftHyphen or (>= FirstMark and <= LastMark);
            if (isShaped || !glyphs.CharacterToGlyphMap.TryGetGlyph(character, out var glyph) || !glyphs.TryGetHorizontalGlyphAdvance(glyph, out width))
            {
                continue;
            }

            _map[character] = glyph;
            _advances[character] = width * scale;
            _isUniform &= Math.Abs(_advances[character] - Cell) < Tolerance;
        }
    }

    /// <summary>Gets the font and weight.</summary>
    internal Typeface Typeface { get; }

    /// <summary>Gets the text size.</summary>
    internal double Size { get; }

    /// <summary>Gets the width of a digit, which is the width of every letter in a monospaced font.</summary>
    internal double Cell { get; }

    /// <summary>Gets the height of a line.</summary>
    internal double LineHeight { get; }

    /// <summary>Gets the distance from the top of a line to the baseline.</summary>
    internal double Baseline { get; }

    /// <summary>Reports whether a character is always drawn by its own glyph.</summary>
    /// <param name="character">Character.</param>
    /// <returns>Whether it needs no shaping.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool IsSimple(char character) => character is '\t' || (character < SimpleCharacters && _map[character] != 0);

    /// <summary>Reports whether text needs no shaping.</summary>
    /// <param name="text">One line.</param>
    /// <returns>Whether every character has its own glyph.</returns>
    internal bool IsSimple(string text)
    {
        foreach (var character in text)
        {
            if (!IsSimple(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Measures the left edge of every character when their widths differ.</summary>
    /// <param name="text">One line.</param>
    /// <returns>The edges and the end of the line, or null when each character has the width of a cell.</returns>
    internal double[]? Edges(string text)
    {
        if (_isUniform && !text.Contains('\t', StringComparison.Ordinal) && IsSimple(text))
        {
            return null;
        }

        var edges = new double[text.Length + 1];
        var tab = Cell * CodeCommands.TabSize;
        for (var index = 0; index < text.Length; index++)
        {
            var left = edges[index];
            edges[index + 1] = text[index] switch
            {
                '\t' => (Math.Floor((left / tab) + Tolerance) + 1) * tab,
                < (char)SimpleCharacters and var simple when _map[simple] != 0 => left + _advances[simple],
                >= FirstWide and var wide when !char.IsSurrogate(wide) => left + Cell + Cell,
                _ => left + Cell,
            };
        }

        return edges;
    }

    /// <summary>Creates the glyphs of a part of a line that needs no shaping.</summary>
    /// <param name="text">One line.</param>
    /// <param name="start">First character.</param>
    /// <param name="end">Column after the last character.</param>
    /// <param name="edges">Result of <see cref="Edges"/>.</param>
    /// <returns>The glyphs, whose baseline starts at the origin, or null without a font file.</returns>
    internal GlyphRun? Place(string text, int start, int end, double[]? edges)
    {
        if (_glyphs is not { } typeface)
        {
            return null;
        }

        var glyphs = new List<GlyphInfo>(end - start);
        for (var index = start; index < end; index++)
        {
            var character = text[index] is '\t' ? FirstPrintable : text[index];
            glyphs.Add(new(_map[character], index - start, edges is null ? Cell : edges[index + 1] - edges[index]));
        }

        return new(typeface, Size, text.AsMemory(start, end - start), glyphs, new Point(0, 0));
    }

    /// <summary>Lays out text with every script and font.</summary>
    /// <param name="text">Text.</param>
    /// <param name="brush">Color of the text.</param>
    /// <returns>Shaped text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal FormattedText Shape(string text, IBrush? brush) => new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface, Size, brush);
}
