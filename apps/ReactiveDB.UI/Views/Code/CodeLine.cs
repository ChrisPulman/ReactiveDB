// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Views.Code;

/// <summary>One line prepared for drawing. Only the visible part of a long line is prepared.</summary>
internal sealed class CodeLine : IDisposable
{
    /// <summary>Longest line with scripts that need shaping. In longer lines such characters are placed one by one.</summary>
    private const int MaximumShaped = 4_000;

    /// <summary>Columns prepared beside the visible ones.</summary>
    private const int Reserve = 400;

    /// <summary>Font of the line.</summary>
    private readonly CodeFont _font;

    /// <summary>Text of the line.</summary>
    private readonly string _text;

    /// <summary>Tokens of the line.</summary>
    private readonly List<CodeToken> _tokens;

    /// <summary>Brush of each kind of token.</summary>
    private readonly IBrush?[] _brushes;

    /// <summary>Shaped line, or null when every character has its own glyph.</summary>
    private readonly TextLayout? _layout;

    /// <summary>Left edge of every character, or null when all have the same width.</summary>
    private readonly double[]? _edges;

    /// <summary>Prepared parts with the position of their left edge.</summary>
    private readonly List<(double Left, GlyphRun? Glyphs, FormattedText? Text, IBrush? Brush)> _parts = [];

    /// <summary>First prepared column.</summary>
    private int _from;

    /// <summary>Column after the last prepared one.</summary>
    private int _to;

    /// <summary>Initializes a new instance of the <see cref="CodeLine"/> class.</summary>
    /// <param name="font">Font of the line.</param>
    /// <param name="text">Text of the line.</param>
    /// <param name="tokens">Tokens of the line. Without any the line is drawn in the color of words.</param>
    /// <param name="brushes">Brush of each kind of token.</param>
    internal CodeLine(CodeFont font, string text, List<CodeToken> tokens, IBrush?[] brushes)
    {
        _font = font;
        _text = text;
        _tokens = tokens;
        _brushes = brushes;
        if (text.Length <= MaximumShaped && !font.IsSimple(text))
        {
            _layout = CreateLayout();
            Width = _layout.WidthIncludingTrailingWhitespace;
            return;
        }

        _edges = font.Edges(text);
        Width = _edges is null ? text.Length * font.Cell : _edges[^1];
    }

    /// <summary>Gets the width of the line.</summary>
    internal double Width { get; }

    /// <inheritdoc/>
    public void Dispose()
    {
        Clear();
        _layout?.Dispose();
    }

    /// <summary>Gets the left edge of a character.</summary>
    /// <param name="column">Column of the character, or the length of the line.</param>
    /// <returns>Distance from the start of the line.</returns>
    internal double Left(int column)
    {
        var limited = Math.Clamp(column, 0, _text.Length);
        if (_layout is not null)
        {
            return limited == _text.Length ? Width : _layout.HitTestTextPosition(limited).X;
        }

        return _edges is null ? limited * _font.Cell : _edges[limited];
    }

    /// <summary>Finds the place between two characters that is nearest to a position.</summary>
    /// <param name="left">Distance from the start of the line.</param>
    /// <returns>The column.</returns>
    internal int Column(double left)
    {
        if (left <= 0)
        {
            return 0;
        }

        if (left >= Width)
        {
            return _text.Length;
        }

        if (_layout is not null)
        {
            var hit = _layout.HitTestPoint(new(left, 0)).CharacterHit;
            return Math.Min(_text.Length, hit.FirstCharacterIndex + hit.TrailingLength);
        }

        if (_edges is null)
        {
            return Math.Min(_text.Length, (int)Math.Round(left / _font.Cell));
        }

        var index = Array.BinarySearch(_edges, left);
        if (index >= 0)
        {
            return index;
        }

        var next = ~index;
        var column = left - _edges[next - 1] < _edges[next] - left ? next - 1 : next;
        return column < _text.Length && char.IsLowSurrogate(_text[column]) ? column + 1 : column;
    }

    /// <summary>Draws the line.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="origin">Top left corner of the line.</param>
    /// <param name="left">Distance from the start of the line to the first visible position.</param>
    /// <param name="width">Visible width.</param>
    internal void Draw(DrawingContext context, Point origin, double left, double width)
    {
        if (_layout is not null)
        {
            _layout.Draw(context, new(origin.X, origin.Y + _font.Baseline - _layout.Baseline));
            return;
        }

        Prepare(Column(left), Column(left + width) + 1);
        foreach (var (start, glyphs, text, brush) in _parts)
        {
            if (text is not null)
            {
                context.DrawText(text, new(origin.X + start, origin.Y + _font.Baseline - text.Baseline));
                continue;
            }

            using (context.PushTransform(Matrix.CreateTranslation(origin.X + start, origin.Y + _font.Baseline)))
            {
                context.DrawGlyphRun(brush, glyphs!);
            }
        }
    }

    /// <summary>Releases the prepared parts.</summary>
    private void Clear()
    {
        foreach (var part in _parts)
        {
            part.Glyphs?.Dispose();
        }

        _parts.Clear();
    }

    /// <summary>Lays out a line that needs shaping.</summary>
    /// <returns>The layout.</returns>
    private TextLayout CreateLayout()
    {
        var styles = new List<ValueSpan<TextRunProperties>>(_tokens.Count);
        foreach (var token in _tokens)
        {
            styles.Add(new(token.Start, token.Length, new GenericTextRunProperties(_font.Typeface, _font.Size, foregroundBrush: _brushes[(int)token.Kind])));
        }

        return new(_text, _font.Typeface, _font.Size, _brushes[(int)CodeTokenKind.Word], textStyleOverrides: styles);
    }

    /// <summary>Prepares the visible columns and some beside them.</summary>
    /// <param name="first">First visible column.</param>
    /// <param name="last">Column after the last visible one.</param>
    private void Prepare(int first, int last)
    {
        last = Math.Min(last, _text.Length);
        if (first >= _from && last <= _to)
        {
            return;
        }

        Clear();
        _from = Math.Max(0, first - Reserve);
        _to = Math.Min(_text.Length, last + Reserve);
        var start = _from;
        var brush = _brushes[(int)CodeTokenKind.Word];
        for (var index = FirstToken(_from); index < _tokens.Count && _tokens[index].Start < _to; index++)
        {
            var next = _brushes[(int)_tokens[index].Kind];
            if (ReferenceEquals(next, brush))
            {
                continue;
            }

            var end = Math.Max(start, _tokens[index].Start);
            Add(start, end, brush);
            start = end;
            brush = next;
        }

        Add(start, _to, brush);
    }

    /// <summary>Finds the first token that ends after a column.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Index of the token.</returns>
    private int FirstToken(int column)
    {
        var (low, high) = (0, _tokens.Count);
        while (low < high)
        {
            var middle = (low + high) >> 1;
            if (_tokens[middle].End <= column)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>Adds text of one color.</summary>
    /// <param name="start">First column.</param>
    /// <param name="end">Column after the last one.</param>
    /// <param name="brush">Color of the text.</param>
    private void Add(int start, int end, IBrush? brush)
    {
        while (start < end)
        {
            var isSimple = _font.IsSimple(_text[start]);
            var stop = start + 1;
            while (stop < end && _font.IsSimple(_text[stop]) == isSimple)
            {
                stop++;
            }

            var glyphs = isSimple ? _font.Place(_text, start, stop, _edges) : null;
            _parts.Add((Left(start), glyphs, glyphs is null ? _font.Shape(_text[start..stop], brush) : null, brush));
            start = stop;
        }
    }
}
