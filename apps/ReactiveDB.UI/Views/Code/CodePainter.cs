// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Views.Code;

/// <summary>Draws the visible lines of an editor and keeps them for the next time.</summary>
/// <param name="editor">Editor.</param>
internal sealed class CodePainter(CodeEditor editor) : IDisposable
{
    /// <summary>Prepared lines kept beside the visible ones.</summary>
    private const int Kept = 400;

    /// <summary>Longest line whose tokens are colored.</summary>
    private const int MaximumColored = 100_000;

    /// <summary>Width of the bar beside a statement.</summary>
    private const double BarWidth = 3;

    /// <summary>Distance between two waves below an error.</summary>
    private const double WaveWidth = 3;

    /// <summary>Prepared lines.</summary>
    private readonly Dictionary<CodeLineKey, CodeLine> _lines = [];

    /// <summary>Prepared lines that are only kept while composed text is inside of them.</summary>
    private CodeLine? _composed;

    /// <summary>Gets the width of the widest line that was drawn since the last change.</summary>
    internal double Widest { get; private set; }

    /// <summary>Gets the width of the text that is being composed.</summary>
    internal double PreeditWidth => editor.Preedit.Length == 0 ? 0 : editor.Font.Shape(editor.Preedit, null).WidthIncludingTrailingWhitespace;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Clear();

    /// <summary>Forgets the prepared lines, for example because the colors changed.</summary>
    internal void Clear()
    {
        foreach (var line in _lines.Values)
        {
            line.Dispose();
        }

        _lines.Clear();
        _composed?.Dispose();
        _composed = null;
        Widest = 0;
    }

    /// <summary>Measures the lines again, because the widest one can have changed.</summary>
    internal void ForgetWidth() => Widest = 0;

    /// <summary>Prepares a line.</summary>
    /// <param name="index">Zero-based line.</param>
    /// <returns>The prepared line.</returns>
    internal CodeLine Line(int index)
    {
        var text = editor.Buffer.Text[index];
        var key = new CodeLineKey(text, editor.States.Start(index));
        ref var line = ref CollectionsMarshal.GetValueRefOrAddDefault(_lines, key, out _);
        line ??= Prepare(text, key.State);
        Widest = Math.Max(Widest, line.Width);
        return line;
    }

    /// <summary>Draws the editor.</summary>
    /// <param name="context">Destination.</param>
    internal void Draw(DrawingContext context)
    {
        if (_lines.Count > Kept)
        {
            Clear();
        }

        var size = editor.Bounds.Size;
        context.FillRectangle(editor.Colors[Palette.Surface] ?? Brushes.Transparent, new(size));
        var (first, last) = editor.VisibleLines;
        var text = new Rect(editor.Gutter, 0, Math.Max(0, size.Width - editor.Gutter), size.Height);
        using (context.PushClip(text))
        {
            DrawBackground(context, first, last);
            for (var line = first; line <= last; line++)
            {
                DrawLine(context, line);
            }

            DrawError(context, first, last);
            DrawCaret(context);
        }

        DrawGutter(context, first, last);
    }

    /// <summary>Divides a line into tokens and prepares it.</summary>
    /// <param name="text">Text of the line.</param>
    /// <param name="state">State at its start.</param>
    /// <returns>The prepared line.</returns>
    private CodeLine Prepare(string text, int state)
    {
        var tokens = new List<CodeToken>();
        if (text.Length <= MaximumColored)
        {
            var scanner = new CodeScanner(editor.Syntax, text, state);
            while (scanner.MoveNext())
            {
                tokens.Add(scanner.Current);
            }
        }

        return new(editor.Font, text, tokens, editor.Colors.Text);
    }

    /// <summary>Draws everything behind the text.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="first">First visible line.</param>
    /// <param name="last">Last visible line.</param>
    private void DrawBackground(DrawingContext context, int first, int last)
    {
        var selection = editor.Buffer.Selection;
        if (selection.IsEmpty && editor.IsFocused)
        {
            context.FillRectangle(editor.Colors[Palette.Stripe]!, new(editor.Gutter, editor.Top(selection.Caret.Line), editor.Bounds.Width, editor.Font.LineHeight));
        }

        for (var index = FirstMatch(first); index < editor.Matches.Count && editor.Matches[index].Start.Line <= last; index++)
        {
            Fill(context, editor.Matches[index], Palette.Match, first, last);
        }

        Fill(context, selection, Palette.Selection, first, last);
        if (!editor.IsFocused || !selection.IsEmpty || CodeBrackets.Find(editor.Buffer.Text, editor.States, editor.Syntax, selection.Caret) is not { } pair)
        {
            return;
        }

        DrawBracket(context, pair.Bracket);
        DrawBracket(context, pair.Other);
    }

    /// <summary>Finds the first match that is not above the visible lines.</summary>
    /// <param name="line">First visible line.</param>
    /// <returns>Index of the match.</returns>
    private int FirstMatch(int line)
    {
        var (low, high) = (0, editor.Matches.Count);
        while (low < high)
        {
            var middle = (low + high) >> 1;
            if (editor.Matches[middle].End.Line < line)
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

    /// <summary>Fills the area behind a part of the text.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="range">Part of the text.</param>
    /// <param name="key">Palette entry.</param>
    /// <param name="first">First visible line.</param>
    /// <param name="last">Last visible line.</param>
    private void Fill(DrawingContext context, CodeRange range, string key, int first, int last)
    {
        if (range.IsEmpty)
        {
            return;
        }

        var (start, end) = (range.Start, range.End);
        for (var line = Math.Max(first, start.Line); line <= Math.Min(last, end.Line); line++)
        {
            var left = line == start.Line ? editor.X(start) : editor.X(new(line, 0));

            // A selected line ending is shown as half a character.
            var right = line == end.Line ? editor.X(end) : editor.X(new(line, int.MaxValue)) + (editor.Font.Cell / (1 + 1));
            context.FillRectangle(editor.Colors[key]!, new(left, editor.Top(line), Math.Max(0, right - left), editor.Font.LineHeight));
        }
    }

    /// <summary>Draws a frame around a bracket.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="position">Place of the bracket.</param>
    private void DrawBracket(DrawingContext context, CodePosition position)
    {
        const double half = 0.5;
        var left = editor.X(position);
        var width = editor.X(position with { Column = position.Column + 1 }) - left;
        context.DrawRectangle(new Pen(editor.Colors[Palette.Border]), new(left + half, editor.Top(position.Line) + half, width - 1, editor.Font.LineHeight - 1));
    }

    /// <summary>Draws one line of text.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="index">Line.</param>
    private void DrawLine(DrawingContext context, int index)
    {
        var line = editor.Preedit.Length != 0 && index == editor.Buffer.Caret.Line ? Compose(index) : Line(index);
        line.Draw(context, new(editor.Gutter - editor.Offset.X, editor.Top(index)), editor.Offset.X, editor.Viewport.Width);
    }

    /// <summary>Prepares the line of the caret with the text that is being composed and underlines it.</summary>
    /// <param name="index">Line.</param>
    /// <returns>The prepared line.</returns>
    private CodeLine Compose(int index)
    {
        _composed?.Dispose();
        _composed = Prepare(editor.Buffer.Text[index].Insert(editor.Buffer.Caret.Column, editor.Preedit), editor.States.Start(index));
        return _composed;
    }

    /// <summary>Draws a wavy line below an error.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="first">First visible line.</param>
    /// <param name="last">Last visible line.</param>
    private void DrawError(DrawingContext context, int first, int last)
    {
        if (editor.Preedit.Length != 0)
        {
            var area = editor.CaretArea;
            context.FillRectangle(editor.Colors[Palette.Accent]!, new(area.X - PreeditWidth, area.Bottom - 1, PreeditWidth, 1));
        }

        if (editor.Error is not { } error)
        {
            return;
        }

        var pen = new Pen(editor.Colors[Palette.Danger], 1 + (1 / WaveWidth));
        for (var line = Math.Max(first, error.Start.Line); line <= Math.Min(last, error.End.Line); line++)
        {
            var left = Math.Max(editor.Gutter, line == error.Start.Line ? editor.X(error.Start) : editor.X(new(line, 0)));
            var right = Math.Min(editor.Bounds.Width, Math.Max(left + editor.Font.Cell, line == error.End.Line ? editor.X(error.End) : editor.X(new(line, int.MaxValue))));
            var bottom = editor.Top(line) + editor.Font.LineHeight - 1;
            var isUp = true;
            for (var x = left; x < right; x += WaveWidth)
            {
                context.DrawLine(pen, new(x, isUp ? bottom : bottom - WaveWidth), new(x + WaveWidth, isUp ? bottom - WaveWidth : bottom));
                isUp = !isUp;
            }
        }
    }

    /// <summary>Draws the caret.</summary>
    /// <param name="context">Destination.</param>
    private void DrawCaret(DrawingContext context)
    {
        if (editor.IsCaretVisible)
        {
            context.FillRectangle(editor.Colors[Palette.Text]!, editor.CaretArea);
        }
    }

    /// <summary>Draws the line numbers and the bars beside statements.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="first">First visible line.</param>
    /// <param name="last">Last visible line.</param>
    private void DrawGutter(DrawingContext context, int first, int last)
    {
        var right = editor.Gutter - CodeEditor.TextMargin;
        var caret = editor.Buffer.Caret.Line;
        for (var line = first; line <= last; line++)
        {
            var isError = editor.Error is { } error && line >= error.Start.Line && line <= error.End.Line;
            var ordinary = line == caret ? Palette.Text : Palette.Muted;
            var number = editor.Font.Shape((line + 1).ToString(CultureInfo.InvariantCulture), editor.Colors[isError ? Palette.Danger : ordinary]);
            context.DrawText(number, new(right - number.Width, editor.Top(line) + editor.Font.Baseline - number.Baseline));
        }

        DrawBar(context, editor.Active, Palette.Border);
        DrawBar(context, editor.Ran, Palette.Accent);
    }

    /// <summary>Draws the bar beside a statement.</summary>
    /// <param name="context">Destination.</param>
    /// <param name="range">Statement, or null.</param>
    /// <param name="key">Palette entry.</param>
    private void DrawBar(DrawingContext context, CodeRange? range, string key)
    {
        if (range is not { } part)
        {
            return;
        }

        var top = Math.Max(0, editor.Top(part.Start.Line));
        var bottom = Math.Min(editor.Bounds.Height, editor.Top(part.End.Line + 1));
        if (bottom > top)
        {
            context.FillRectangle(editor.Colors[key]!, new(editor.Gutter - CodeEditor.TextMargin + BarWidth, top, BarWidth, bottom - top));
        }
    }
}
