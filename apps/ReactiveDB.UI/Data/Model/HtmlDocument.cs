// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Text;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Writes a document as one HTML page without other files. It follows the light or dark setting of the reader and can be printed.</summary>
internal sealed class HtmlDocument : IDocument
{
    /// <summary>Style sheet.</summary>
    private const string Style = """
        :root { color-scheme: light dark; --text: #1c1c28; --muted: #5b5f73; --back: #ffffff; --surface: #ffffff; --head: #eef1f7; --line: #c5cad8; --accent: #5b2bd4; }
        @media (prefers-color-scheme: dark) {
            :root { --text: #e8eaf2; --muted: #9ba3b8; --back: #14181f; --surface: #0f1319; --head: #1d232d; --line: #3b4454; --accent: #b79cff; }
        }
        body { font: 15px/1.5 Inter, "Segoe UI", Helvetica, Arial, sans-serif; color: var(--text); background: var(--back); max-width: 76rem; margin: 0 auto; padding: 1.5rem; }
        h1 { font-size: 1.7rem; margin: 0 0 .5rem; }
        h2 { font-size: 1.25rem; margin: 2.2rem 0 .5rem; padding-top: .8rem; border-top: 1px solid var(--line); }
        h3 { font-size: 1rem; margin: 1.2rem 0 .4rem; }
        p { margin: .4rem 0; max-width: 60rem; }
        a { color: var(--accent); }
        .wide { overflow-x: auto; }
        table { border-collapse: collapse; margin: .5rem 0; }
        th, td { border: 1px solid var(--line); padding: .25rem .6rem; text-align: left; vertical-align: top; }
        th { background: var(--head); font-weight: 600; }
        td.number { text-align: right; font-variant-numeric: tabular-nums; }
        code, pre { font-family: "JetBrains Mono", Consolas, Menlo, monospace; font-size: .85rem; }
        pre { background: var(--head); padding: .7rem .9rem; white-space: pre-wrap; overflow-wrap: anywhere; border-radius: 4px; }
        svg { max-width: 100%; height: auto; border: 1px solid var(--line); border-radius: 4px; }
        @media print { h2 { break-after: avoid; } tr { break-inside: avoid; } }
        """;

    /// <summary>The page.</summary>
    private readonly StringBuilder _text = new();

    /// <summary>Initializes a new instance of the <see cref="HtmlDocument"/> class.</summary>
    /// <param name="title">Title in the browser tab.</param>
    internal HtmlDocument(string title) => _text
        .Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n<title>")
        .Append(Escape(title)).Append("</title>\n<style>\n").Append(Style).Append("\n</style>\n</head>\n<body>\n");

    /// <inheritdoc/>
    public void Heading(int level, string text, string? anchor = null)
    {
        _ = _text.Append("<h").Append(level);
        if (anchor is not null)
        {
            _ = _text.Append(" id=\"").Append(anchor).Append('"');
        }

        _ = _text.Append('>').Append(Escape(text)).Append("</h").Append(level).Append(">\n");
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Paragraph(string text) => _text.Append("<p>").Append(Escape(text)).Append("</p>\n");

    /// <inheritdoc/>
    public void Table(IReadOnlyList<string> header, IReadOnlyList<IReadOnlyList<DocumentCell>> rows)
    {
        _ = _text.Append("<div class=\"wide\"><table>\n<thead><tr>");
        foreach (var title in header)
        {
            _ = _text.Append("<th scope=\"col\">").Append(Escape(title)).Append("</th>");
        }

        _ = _text.Append("</tr></thead>\n<tbody>\n");
        foreach (var row in rows)
        {
            _ = _text.Append("<tr>");
            foreach (var cell in row)
            {
                _ = _text.Append(cell.IsNumber ? "<td class=\"number\">" : "<td>").Append(Cell(cell)).Append("</td>");
            }

            _ = _text.Append("</tr>\n");
        }

        _ = _text.Append("</tbody>\n</table></div>\n");
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Code(string text) => _text.Append("<pre><code>").Append(Escape(text.Trim())).Append("</code></pre>\n");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Finish() => _text.Append("</body>\n</html>\n").ToString();

    /// <summary>Writes an image into the page.</summary>
    /// <param name="svg">Image that this application wrote.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Image(string svg) => _text.Append(svg);

    /// <summary>Protects text.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Markup that shows the same text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Escape(string text) => WebUtility.HtmlEncode(text);

    /// <summary>Writes a cell.</summary>
    /// <param name="cell">Cell.</param>
    /// <returns>Markup.</returns>
    private static string Cell(DocumentCell cell)
    {
        var text = Escape(cell.Text);
        if (cell.Anchor is not null)
        {
            return $"<a href=\"#{cell.Anchor}\">{text}</a>";
        }

        return cell.IsCode && text.Length != 0 ? $"<code>{text}</code>" : text;
    }
}
