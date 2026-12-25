// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Writes a document as Markdown, which text editors, wikis and source code hosts show.</summary>
internal sealed class MarkdownDocument : IDocument
{
    /// <summary>Characters with a meaning in Markdown.</summary>
    private const string SpecialText = "\\`*_{}[]<>#|~&";

    /// <summary>Characters of the fence around SQL text.</summary>
    private const int FenceLength = 3;

    /// <summary>Set of the special characters.</summary>
    private static readonly SearchValues<char> Special = SearchValues.Create(SpecialText);

    /// <summary>The document.</summary>
    private readonly StringBuilder _text = new();

    /// <inheritdoc/>
    public void Heading(int level, string text, string? anchor = null)
    {
        if (anchor is not null)
        {
            _ = _text.Append("<a id=\"").Append(anchor).Append("\"></a>\n\n");
        }

        _ = _text.Append('#', level).Append(' ').Append(Escape(text)).Append("\n\n");
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Paragraph(string text) => _text.Append(Escape(text)).Append("\n\n");

    /// <inheritdoc/>
    public void Table(IReadOnlyList<string> header, IReadOnlyList<IReadOnlyList<DocumentCell>> rows)
    {
        foreach (var title in header)
        {
            _ = _text.Append("| ").Append(Escape(title)).Append(' ');
        }

        _ = _text.Append("|\n");
        for (var index = 0; index < header.Count; index++)
        {
            _ = _text.Append(rows.Count != 0 && rows[0][index].IsNumber ? "| ---: " : "| --- ");
        }

        _ = _text.Append("|\n");
        foreach (var row in rows)
        {
            foreach (var cell in row)
            {
                _ = _text.Append("| ").Append(Cell(cell)).Append(' ');
            }

            _ = _text.Append("|\n");
        }

        _ = _text.Append('\n');
    }

    /// <inheritdoc/>
    public void Code(string text)
    {
        // A longer fence keeps fences inside the text.
        var length = FenceLength;
        while (text.Contains(new string('`', length), StringComparison.Ordinal))
        {
            length++;
        }

        var fence = new string('`', length);
        _ = _text.Append(fence).Append("sql\n").Append(text.Trim().ReplaceLineEndings("\n")).Append('\n').Append(fence).Append("\n\n");
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Finish() => _text.ToString().TrimEnd('\n') + '\n';

    /// <summary>Writes a cell.</summary>
    /// <param name="cell">Cell.</param>
    /// <returns>Markdown in one line.</returns>
    private static string Cell(DocumentCell cell)
    {
        if (cell.Text.Length == 0)
        {
            return string.Empty;
        }

        if (cell.IsCode && !cell.Text.Contains('`', StringComparison.Ordinal))
        {
            return $"`{cell.Text.ReplaceLineEndings(" ").Replace("|", "\\|", StringComparison.Ordinal)}`";
        }

        return cell.Anchor is null ? Escape(cell.Text) : $"[{Escape(cell.Text)}](#{cell.Anchor})";
    }

    /// <summary>Protects text.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Markdown that shows the same text in one line.</returns>
    private static string Escape(string text)
    {
        var line = text.ReplaceLineEndings(" ");
        if (!line.AsSpan().ContainsAny(Special))
        {
            return line;
        }

        var result = new StringBuilder(line.Length);
        foreach (var character in line)
        {
            _ = Special.Contains(character) ? result.Append('\\').Append(character) : result.Append(character);
        }

        return result.ToString();
    }
}
