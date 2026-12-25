// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Editing commands that work on whole lines.</summary>
internal static class CodeCommands
{
    /// <summary>Columns of one indentation step.</summary>
    internal const int TabSize = 4;

    /// <summary>Mark in front of a commented line.</summary>
    private const string Comment = "-- ";

    /// <summary>Starts another line with the blanks of the present one.</summary>
    /// <param name="buffer">Text.</param>
    internal static void Break(CodeBuffer buffer)
    {
        var start = buffer.Selection.Start;
        var line = buffer.Text[start.Line];
        var indent = Math.Min(start.Column, CodeMotion.Indent(line));
        buffer.Insert($"{CodeText.Break}{line.AsSpan(0, indent)}");
    }

    /// <summary>Indents the selected lines, or adds blanks at the caret.</summary>
    /// <param name="buffer">Text.</param>
    internal static void Indent(CodeBuffer buffer)
    {
        var selection = buffer.Selection;
        if (selection.Start.Line == selection.End.Line)
        {
            buffer.Insert(Unit(buffer.Text, selection.Start.Line, selection.Start.Column));
            return;
        }

        ChangeLines(buffer, line => line.Length == 0 ? null : (0, 0, Unit(buffer.Text, selection.Start.Line, 0)));
    }

    /// <summary>Removes one indentation step from the selected lines.</summary>
    /// <param name="buffer">Text.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void Outdent(CodeBuffer buffer) => ChangeLines(buffer, static line =>
    {
        var length = line is ['\t', ..] ? 1 : Math.Min(TabSize, CodeMotion.Indent(line));
        return length == 0 ? null : (0, length, string.Empty);
    });

    /// <summary>Turns the selected lines into comments, or back when all of them are comments.</summary>
    /// <param name="buffer">Text.</param>
    internal static void ToggleComment(CodeBuffer buffer)
    {
        var mark = Comment.AsSpan().TrimEnd().ToString();
        var (first, last) = Lines(buffer);
        var column = int.MaxValue;
        var isComment = true;
        for (var index = first; index <= last; index++)
        {
            var line = buffer.Text[index];
            var indent = CodeMotion.Indent(line);
            if (indent == line.Length)
            {
                continue;
            }

            column = Math.Min(column, indent);
            isComment &= line.AsSpan(indent).StartsWith(mark, StringComparison.Ordinal);
        }

        if (column == int.MaxValue)
        {
            return;
        }

        ChangeLines(buffer, line =>
        {
            var indent = CodeMotion.Indent(line);
            if (indent == line.Length)
            {
                return null;
            }

            var length = line.AsSpan(indent).StartsWith(Comment, StringComparison.Ordinal) ? Comment.Length : mark.Length;
            return isComment ? (indent, length, string.Empty) : (column, 0, Comment);
        });
    }

    /// <summary>Repeats the selected text, or the line of the caret.</summary>
    /// <param name="buffer">Text.</param>
    internal static void Duplicate(CodeBuffer buffer)
    {
        var selection = buffer.Selection;
        if (selection.IsEmpty)
        {
            DuplicateLines(buffer, true);
            return;
        }

        buffer.Change(() =>
        {
            buffer.Replace(selection.End, selection.End, buffer.Text.Slice(selection.Start, selection.End));
            return new(selection.End, buffer.Caret);
        });
    }

    /// <summary>Repeats the selected lines.</summary>
    /// <param name="buffer">Text.</param>
    /// <param name="down">Whether the copy below becomes selected, otherwise the one above.</param>
    internal static void DuplicateLines(CodeBuffer buffer, bool down)
    {
        var (first, last) = Lines(buffer);
        var selection = buffer.Selection;
        var end = new CodePosition(last, buffer.Text[last].Length);
        buffer.Change(() =>
        {
            buffer.Replace(end, end, $"{CodeText.Break}{buffer.Text.Slice(new(first, 0), end)}");
            return down ? Shift(selection, last - first + 1) : selection;
        });
    }

    /// <summary>Moves the selected lines above or below their neighbor.</summary>
    /// <param name="buffer">Text.</param>
    /// <param name="down">Whether to move them down.</param>
    internal static void MoveLines(CodeBuffer buffer, bool down)
    {
        var (first, last) = Lines(buffer);
        if (down ? last + 1 >= buffer.Text.Count : first == 0)
        {
            return;
        }

        var selection = buffer.Selection;
        var neighbor = down ? last + 1 : first - 1;
        var (top, bottom) = down ? (first, neighbor) : (neighbor, last);
        var lines = buffer.Text.Slice(new(first, 0), new(last, buffer.Text[last].Length));
        var other = buffer.Text[neighbor];
        buffer.Change(() =>
        {
            buffer.Replace(new(top, 0), new(bottom, buffer.Text[bottom].Length), down ? $"{other}{CodeText.Break}{lines}" : $"{lines}{CodeText.Break}{other}");
            return Shift(selection, down ? 1 : -1);
        });
    }

    /// <summary>Removes the selected lines.</summary>
    /// <param name="buffer">Text.</param>
    internal static void DeleteLines(CodeBuffer buffer)
    {
        var (first, last) = Lines(buffer);
        var text = buffer.Text;
        var column = buffer.Caret.Column;
        var end = last + 1 < text.Count ? new CodePosition(last + 1, 0) : text.End;
        var start = last + 1 < text.Count || first == 0 ? new CodePosition(first, 0) : new(first - 1, text[first - 1].Length);
        buffer.Change(() =>
        {
            buffer.Replace(start, end, string.Empty);
            return new(text.Limit(new(first, column)));
        });
    }

    /// <summary>Gets the lines that a command changes.</summary>
    /// <param name="buffer">Text.</param>
    /// <returns>The first and last line. A selection that ends at the start of a line does not include it.</returns>
    private static (int First, int Last) Lines(CodeBuffer buffer)
    {
        var (start, end) = (buffer.Selection.Start, buffer.Selection.End);
        return (start.Line, end.Line > start.Line && end.Column == 0 ? end.Line - 1 : end.Line);
    }

    /// <summary>Selects the blanks of an indentation step.</summary>
    /// <param name="text">Text.</param>
    /// <param name="line">Line that shows whether the text uses tabs.</param>
    /// <param name="column">Column of the caret.</param>
    /// <returns>A tab or the blanks up to the next step.</returns>
    private static string Unit(CodeText text, int line, int column)
    {
        var usesTabs = text[line] is ['\t', ..] || (line > 0 && text[line - 1] is ['\t', ..]);
        return usesTabs ? "\t" : new(' ', TabSize - (column % TabSize));
    }

    /// <summary>Moves a selection to other lines.</summary>
    /// <param name="selection">Selection.</param>
    /// <param name="lines">Number of lines.</param>
    /// <returns>The moved selection.</returns>
    private static CodeRange Shift(CodeRange selection, int lines) =>
        new(selection.Anchor with { Line = selection.Anchor.Line + lines }, selection.Caret with { Line = selection.Caret.Line + lines });

    /// <summary>Changes each selected line and keeps the selection on the same text.</summary>
    /// <param name="buffer">Text.</param>
    /// <param name="change">Gets the column, the removed characters and the new text of a line, or null to keep it.</param>
    private static void ChangeLines(CodeBuffer buffer, Func<string, (int Column, int Length, string Text)?> change)
    {
        var (first, last) = Lines(buffer);
        var selection = buffer.Selection;
        buffer.Change(() =>
        {
            for (var line = first; line <= last; line++)
            {
                if (change(buffer.Text[line]) is not { } edit)
                {
                    continue;
                }

                buffer.Replace(new(line, edit.Column), new(line, edit.Column + edit.Length), edit.Text);
                selection = new(Follow(selection.Anchor, line, edit), Follow(selection.Caret, line, edit));
            }

            return selection;
        });

        static CodePosition Follow(CodePosition position, int line, (int Column, int Length, string Text) edit)
        {
            var isBefore = position.Line != line || position.Column < edit.Column || (position.Column == 0 && edit.Text.Length != 0);
            return isBefore ? position : position with { Column = Math.Max(edit.Column, position.Column - edit.Length) + edit.Text.Length };
        }
    }
}
