// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace ReactiveDB;

/// <summary>Writes structured table metadata and worksheet relationships.</summary>
internal static class ExcelTableParts
{
    /// <summary>Maximum letters in a worksheet column address.</summary>
    private const int ColumnLetters = 3;

    /// <summary>Number of letters in the column alphabet.</summary>
    private const int AlphabetLength = 26;

    /// <summary>Writes one validated table and its worksheet relationship.</summary>
    /// <param name="archive">Destination package.</param>
    /// <param name="number">One-based worksheet and table identifier.</param>
    /// <param name="table">Validated table definition.</param>
    /// <param name="rows">Number of worksheet rows including the generated header.</param>
    /// <param name="cancellationToken">Export cancellation.</param>
    /// <returns>A task representing the asynchronous write.</returns>
    internal static async Task WriteAsync(ZipArchive archive, string number, ExcelTableOptions table, int rows, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var columnCount = table.Columns.Count;
        var reference = $"A1:{ColumnName(columnCount)}{rows.ToString(CultureInfo.InvariantCulture)}";
        var xml = new StringBuilder("""
            <?xml version="1.0" encoding="utf-8"?>
            <table xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" id="
            """);
        var scratch = new StringBuilder();
        _ = xml.Append(number).Append("\" name=\"");
        AppendAttribute(xml, scratch, table.Name);
        _ = xml.Append("\" displayName=\"");
        AppendAttribute(xml, scratch, table.Name);
        _ = xml.Append("\" ref=\"").Append(reference).Append("\" headerRowCount=\"1\" totalsRowCount=\"0\" totalsRowShown=\"0\"><autoFilter ref=\"")
            .Append(reference).Append("\"/><tableColumns count=\"")
            .Append(columnCount.ToString(CultureInfo.InvariantCulture)).Append("\">");
        for (var index = 0; index < columnCount; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = xml.Append("<tableColumn id=\"").Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append("\" name=\"");
            AppendAttribute(xml, scratch, table.Columns[index]);
            _ = xml.Append("\"/>");
        }

        _ = xml.Append("""
            </tableColumns><tableStyleInfo name="TableStyleMedium2" showFirstColumn="0" showLastColumn="0" showRowStripes="1" showColumnStripes="0"/></table>
            """);
        var relationships = $$"""
            <?xml version="1.0" encoding="utf-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/table" Target="../tables/table{{number}}.xml"/>
            </Relationships>
            """;
        await ExcelParts.WritePartAsync(archive, $"xl/worksheets/_rels/sheet{number}.xml.rels", relationships, cancellationToken).ConfigureAwait(false);
        await ExcelParts.WritePartAsync(archive, $"xl/tables/table{number}.xml", xml.ToString(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Converts a one-based column ordinal to its worksheet address.</summary>
    /// <param name="column">Validated column ordinal.</param>
    /// <returns>Column letters.</returns>
    private static string ColumnName(int column)
    {
        Span<char> letters = stackalloc char[ColumnLetters];
        var position = letters.Length;
        while (column > 0)
        {
            column--;
            position--;
            letters[position] = (char)('A' + (column % AlphabetLength));
            column /= AlphabetLength;
        }

        return new(letters[position..]);
    }

    /// <summary>Appends spreadsheet text while preserving XML attribute whitespace and quotes.</summary>
    /// <param name="xml">Destination XML.</param>
    /// <param name="scratch">Reusable temporary text buffer.</param>
    /// <param name="value">Unescaped spreadsheet text.</param>
    private static void AppendAttribute(StringBuilder xml, StringBuilder scratch, string value)
    {
        _ = scratch.Clear();
        ExcelText.Append(scratch, value);
        for (var index = 0; index < scratch.Length; index++)
        {
            _ = scratch[index] switch
            {
                '"' => xml.Append("&quot;"),
                '\t' => xml.Append("&#9;"),
                '\n' => xml.Append("&#10;"),
                _ => xml.Append(scratch[index]),
            };
        }
    }
}
