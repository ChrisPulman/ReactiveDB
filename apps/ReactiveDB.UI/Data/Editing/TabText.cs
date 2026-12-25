// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Reads the tab-separated text that spreadsheets put on the clipboard.</summary>
internal static class TabText
{
    /// <summary>Character around a cell that contains tabs or line breaks.</summary>
    private const char Quote = '"';

    /// <summary>Splits text into rows and cells.</summary>
    /// <param name="text">Copied text.</param>
    /// <param name="maximumRows">Largest number of rows.</param>
    /// <returns>Rows of cells. A line break at the end does not start another row.</returns>
    /// <exception cref="InvalidOperationException">The text has more rows.</exception>
    internal static List<string[]> Parse(string text, int maximumRows)
    {
        var rows = new List<string[]>();
        var cells = new List<string>();
        var position = 0;
        while (position < text.Length)
        {
            var (cell, next) = Cell(text, position);
            cells.Add(cell);
            if (next < text.Length && text[next] == '\t')
            {
                position = next + 1;
                if (position < text.Length)
                {
                    continue;
                }

                cells.Add(string.Empty);
            }

            position = text.AsSpan(next).StartsWith("\r\n") ? next + "\r\n".Length : Math.Max(position, next + 1);
            if (rows.Count == maximumRows)
            {
                throw new InvalidOperationException($"Paste at most {maximumRows:N0} rows here. Import larger data instead.");
            }

            rows.Add([.. cells]);
            cells.Clear();
        }

        return rows;
    }

    /// <summary>Reads one cell.</summary>
    /// <param name="text">Copied text.</param>
    /// <param name="start">First character.</param>
    /// <returns>The value and the position of the character after it.</returns>
    private static (string Value, int Next) Cell(string text, int start)
    {
        if (text[start] == Quote && Quoted(text, start + 1) is { } quoted)
        {
            return quoted;
        }

        var length = text.AsSpan(start).IndexOfAny('\t', '\r', '\n');
        return length < 0 ? (text[start..], text.Length) : (text[start..(start + length)], start + length);
    }

    /// <summary>Reads a quoted cell.</summary>
    /// <param name="text">Copied text.</param>
    /// <param name="start">First character after the quote.</param>
    /// <returns>The cell, or null when the quote belongs to ordinary text.</returns>
    private static (string Value, int Next)? Quoted(string text, int start)
    {
        var value = new StringBuilder();
        for (var index = start; index < text.Length; index++)
        {
            if (text[index] != Quote)
            {
                _ = value.Append(text[index]);
                continue;
            }

            index++;
            if (index < text.Length && text[index] == Quote)
            {
                _ = value.Append(Quote);
                continue;
            }

            return index == text.Length || text[index] is '\t' or '\r' or '\n' ? (value.ToString(), index) : null;
        }

        return null;
    }
}
