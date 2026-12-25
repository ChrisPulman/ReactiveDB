// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.UI.State.Code;

/// <summary>Text divided into lines, so that a change costs the changed lines and not the whole text.</summary>
internal sealed class CodeText
{
    /// <summary>Line ending inside the application.</summary>
    internal const char Break = '\n';

    /// <summary>Line ending of files made on other systems than Windows.</summary>
    private const string ShortBreak = "\n";

    /// <summary>Line ending of files made on Windows.</summary>
    private const string FileBreak = "\r\n";

    /// <summary>Characters that end a line.</summary>
    private static readonly SearchValues<char> Breaks = SearchValues.Create("\r\n");

    /// <summary>Lines without their endings. There is always one.</summary>
    private readonly List<string> _lines = [string.Empty];

    /// <summary>Offset of each line. Only the first <see cref="_known"/> are valid.</summary>
    private readonly List<int> _offsets = [0];

    /// <summary>Lines whose offset is valid.</summary>
    private int _known = 1;

    /// <summary>Complete text of the present version, or null until it is needed.</summary>
    private string? _text = string.Empty;

    /// <summary>Gets the number of lines.</summary>
    internal int Count => _lines.Count;

    /// <summary>Gets the number of changes made so far.</summary>
    internal int Version { get; private set; }

    /// <summary>Gets the line ending of the file that the text came from.</summary>
    internal string FileEnding { get; private set; } = ShortBreak;

    /// <summary>Gets the number of characters.</summary>
    internal int Length => Offset(_lines.Count - 1) + _lines[^1].Length;

    /// <summary>Gets a value indicating whether the text has no visible character.</summary>
    internal bool IsBlank => _lines.TrueForAll(string.IsNullOrWhiteSpace);

    /// <summary>Gets the place after the last character.</summary>
    internal CodePosition End => new(_lines.Count - 1, _lines[^1].Length);

    /// <summary>Gets a line without its ending.</summary>
    /// <param name="line">Zero-based line.</param>
    internal string this[int line] => _lines[line];

    /// <inheritdoc/>
    public override string ToString() => _text ??= string.Join(Break, _lines);

    /// <summary>Divides text at every kind of line ending.</summary>
    /// <param name="text">Text.</param>
    /// <returns>At least one line.</returns>
    internal static List<string> Divide(string text)
    {
        var lines = new List<string>();
        var start = 0;
        while (text.AsSpan(start).IndexOfAny(Breaks) is >= 0 and var length)
        {
            var end = start + length;
            lines.Add(text[start..end]);
            start = end + (text[end] is '\r' && end + 1 < text.Length && text[end + 1] is '\n' ? FileBreak.Length : 1);
        }

        lines.Add(text[start..]);
        return lines;
    }

    /// <summary>Copies the present lines for work on another thread.</summary>
    /// <returns>The lines.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string[] Copy() => [.. _lines];

    /// <summary>Remembers how the file that the text came from ends its lines.</summary>
    /// <param name="text">Text of the file.</param>
    internal void DetectEnding(string text)
    {
        var first = text.IndexOf('\n', StringComparison.Ordinal);
        FileEnding = first > 0 && text[first - 1] is '\r' ? FileBreak : ShortBreak;
    }

    /// <summary>Replaces a part of the text.</summary>
    /// <param name="start">First replaced place.</param>
    /// <param name="end">Place after the last replaced character.</param>
    /// <param name="text">New text.</param>
    /// <returns>The place after the new text.</returns>
    internal CodePosition Replace(CodePosition start, CodePosition end, string text)
    {
        var inserted = Divide(text);
        var last = inserted.Count - 1;
        var result = new CodePosition(start.Line + last, (last == 0 ? start.Column : 0) + inserted[last].Length);
        var head = _lines[start.Line].AsSpan(0, start.Column);
        var tail = _lines[end.Line].AsSpan(end.Column);
        if (last == 0)
        {
            inserted[0] = string.Concat(head, inserted[0], tail);
        }
        else
        {
            inserted[0] = string.Concat(head, inserted[0]);
            inserted[last] = string.Concat(inserted[last], tail);
        }

        var removed = end.Line - start.Line + 1;
        if (removed == 1 && last == 0)
        {
            _lines[start.Line] = inserted[0];
        }
        else
        {
            _lines.RemoveRange(start.Line, removed);
            _lines.InsertRange(start.Line, inserted);
        }

        _known = Math.Min(_known, start.Line + 1);
        _text = null;
        Version++;
        return result;
    }

    /// <summary>Reads a part of the text.</summary>
    /// <param name="start">First place.</param>
    /// <param name="end">Place after the last character.</param>
    /// <returns>The text with <see cref="Break"/> between its lines.</returns>
    internal string Slice(CodePosition start, CodePosition end)
    {
        if (start.Line == end.Line)
        {
            return _lines[start.Line][start.Column..end.Column];
        }

        var text = new System.Text.StringBuilder();
        _ = text.Append(_lines[start.Line], start.Column, _lines[start.Line].Length - start.Column).Append(Break);
        for (var line = start.Line + 1; line < end.Line; line++)
        {
            _ = text.Append(_lines[line]).Append(Break);
        }

        return text.Append(_lines[end.Line], 0, end.Column).ToString();
    }

    /// <summary>Gets the number of characters before a line.</summary>
    /// <param name="line">Zero-based line.</param>
    /// <returns>Offset of its first character.</returns>
    internal int Offset(int line)
    {
        if (_offsets.Count > _lines.Count)
        {
            _offsets.RemoveRange(_lines.Count, _offsets.Count - _lines.Count);
        }

        for (; _known <= line; _known++)
        {
            var offset = _offsets[_known - 1] + _lines[_known - 1].Length + 1;
            if (_known < _offsets.Count)
            {
                _offsets[_known] = offset;
            }
            else
            {
                _offsets.Add(offset);
            }
        }

        return _offsets[line];
    }

    /// <summary>Gets the number of characters before a place.</summary>
    /// <param name="position">Place.</param>
    /// <returns>Offset in the complete text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Offset(CodePosition position) => Offset(position.Line) + position.Column;

    /// <summary>Finds the place of an offset.</summary>
    /// <param name="offset">Offset in the complete text, limited to its length.</param>
    /// <returns>The place.</returns>
    internal CodePosition Position(int offset)
    {
        var limited = Math.Clamp(offset, 0, Length);
        var line = _offsets.BinarySearch(0, _lines.Count, limited, null);
        line = line < 0 ? ~line - 1 : line;
        return new(line, Math.Min(limited - _offsets[line], _lines[line].Length));
    }

    /// <summary>Moves a place into the text.</summary>
    /// <param name="position">Any place.</param>
    /// <returns>The nearest existing place.</returns>
    internal CodePosition Limit(CodePosition position)
    {
        var line = Math.Clamp(position.Line, 0, _lines.Count - 1);
        return new(line, Math.Clamp(position.Column, 0, _lines[line].Length));
    }
}
