// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Writes values into Markdown tables, so that a reader sees the same text and nothing in a value becomes a link, a picture or a tag.</summary>
internal static class MarkdownText
{
    /// <summary>Character that has a meaning only at the edge of a word.</summary>
    private const char Underscore = '_';

    /// <summary>Characters that need a change.</summary>
    private static readonly SearchValues<char> Special = SearchValues.Create("\\|*`~[&<_\r\n\f\u0085\u2028\u2029");

    /// <summary>Escapes text for a cell of a table.</summary>
    /// <param name="text">Text.</param>
    /// <returns>One line.</returns>
    internal static string Cell(string text)
    {
        if (!text.AsSpan().ContainsAny(Special))
        {
            return text;
        }

        var cell = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            _ = text[index] switch
            {
                '\\' or '|' or '*' or '`' or '~' or '[' => cell.Append('\\').Append(text[index]),
                Underscore when !IsInWord(text, index) => cell.Append('\\').Append(Underscore),
                '&' => cell.Append("&amp;"),
                '<' => cell.Append("&lt;"),
                _ => cell.Append(text[index]),
            };
        }

        return cell.ToString().ReplaceLineEndings("<br>");
    }

    /// <summary>Reports whether an underscore stands between two letters or digits, as in most column names. It has no meaning there.</summary>
    /// <param name="text">Text.</param>
    /// <param name="index">Position of the underscore.</param>
    /// <returns>Whether it can stay.</returns>
    private static bool IsInWord(string text, int index) =>
        index != 0 && index != text.Length - 1 && char.IsLetterOrDigit(text[index - 1]) && char.IsLetterOrDigit(text[index + 1]);
}
