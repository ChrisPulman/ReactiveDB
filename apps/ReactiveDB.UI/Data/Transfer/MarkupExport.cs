// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Text;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Writes tables for people: Markdown and web pages.</summary>
internal static class MarkupExport
{
    /// <summary>Characters collected before they are written.</summary>
    private const int BufferSize = 1 << 15;

    /// <summary>Appearance of a web page, which follows the light or dark setting of the reader.</summary>
    private const string Style =
        ":root{color-scheme:light dark}body{font:14px system-ui,sans-serif;margin:1.5rem}table{border-collapse:collapse}"
        + "th,td{border:1px solid #8886;padding:.25rem .6rem;text-align:left;vertical-align:top;white-space:pre-wrap}th{position:sticky;top:0;background:Canvas}"
        + ".n{text-align:right;font-variant-numeric:tabular-nums}.m{opacity:.6}";

    /// <summary>Encoding of the files.</summary>
    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Writes a Markdown table.</summary>
    /// <param name="tables">One table.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>No remark.</returns>
    internal static async Task<string?> MarkdownAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        var rows = tables[0];
        await using var writer = new StreamWriter(stream, Utf8, BufferSize, true);
        var line = new StringBuilder("|");
        var rule = new StringBuilder("|");
        foreach (var column in rows.Columns)
        {
            _ = line.Append(' ').Append(Markdown(column.Name)).Append(" |");
            _ = rule.Append(IsNumeric(column) ? " ---: |" : " --- |");
        }

        await writer.WriteAsync(line.Append('\n').Append(rule).Append('\n'), cancellationToken).ConfigureAwait(false);
        var cells = new TextCells(options);
        await foreach (var row in rows.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            _ = line.Clear().Append('|');
            foreach (var value in row)
            {
                _ = line.Append(' ').Append(Markdown(value is null ? options.NullText : cells.Format(value))).Append(" |");
            }

            await writer.WriteAsync(line.Append('\n'), cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>Writes a web page with one table.</summary>
    /// <param name="tables">One table.</param>
    /// <param name="options">Options of the file.</param>
    /// <param name="stream">Destination.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>No remark.</returns>
    internal static async Task<string?> HtmlAsync(IReadOnlyList<TransferRows> tables, ExportOptions options, Stream stream, CancellationToken cancellationToken)
    {
        var rows = tables[0];
        await using var writer = new StreamWriter(stream, Utf8, BufferSize, true);
        var title = WebUtility.HtmlEncode(rows.Name);
        var line = new StringBuilder("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width\">\n<title>")
            .Append(title).Append("</title>\n<style>").Append(Style).Append("</style>\n</head>\n<body>\n<h1>").Append(title).Append("</h1>\n<table>\n<thead><tr>");
        var isNumeric = new bool[rows.Columns.Count];
        for (var index = 0; index < isNumeric.Length; index++)
        {
            isNumeric[index] = IsNumeric(rows.Columns[index]);
            _ = line.Append(isNumeric[index] ? "<th scope=\"col\" class=\"n\">" : "<th scope=\"col\">").Append(WebUtility.HtmlEncode(rows.Columns[index].Name)).Append("</th>");
        }

        await writer.WriteAsync(line.Append("</tr></thead>\n<tbody>\n"), cancellationToken).ConfigureAwait(false);
        var cells = new TextCells(options);
        await foreach (var row in rows.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            _ = line.Clear().Append("<tr>");
            for (var index = 0; index < row.Length; index++)
            {
                _ = row[index] is { } value
                    ? line.Append(isNumeric[index] ? "<td class=\"n\">" : "<td>").Append(WebUtility.HtmlEncode(cells.Format(value))).Append("</td>")
                    : line.Append("<td class=\"m\">").Append(WebUtility.HtmlEncode(options.NullText)).Append("</td>");
            }

            await writer.WriteAsync(line.Append("</tr>\n"), cancellationToken).ConfigureAwait(false);
        }

        await writer.WriteAsync("</tbody>\n</table>\n</body>\n</html>\n".AsMemory(), cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Reports whether numbers are aligned to the right.</summary>
    /// <param name="column">Column.</param>
    /// <returns>Whether it holds numbers.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsNumeric(TransferColumn column) => column.Format.Kind is ValueKind.Integer or ValueKind.Number or ValueKind.Real;

    /// <summary>Escapes text for a cell of a Markdown table.</summary>
    /// <param name="text">Text.</param>
    /// <returns>One line.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Markdown(string text) => text
        .Replace("\\", @"\\", StringComparison.Ordinal)
        .Replace("|", @"\|", StringComparison.Ordinal)
        .Replace("*", @"\*", StringComparison.Ordinal)
        .Replace("`", @"\`", StringComparison.Ordinal)
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .ReplaceLineEndings("<br>");
}
