// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Security;
using System.Text;

namespace ReactiveDB;

/// <summary>Writes the package metadata for a multi-worksheet workbook.</summary>
internal static class ExcelParts
{
    /// <summary>General, calendar, clock, timestamp and elapsed number formats.</summary>
    private const string Styles = """
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>
          <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
          <borders count="1"><border/></borders>
          <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
          <cellXfs count="5">
            <xf numFmtId="0" xfId="0"/>
            <xf numFmtId="14" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="21" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="22" xfId="0" applyNumberFormat="1"/>
            <xf numFmtId="46" xfId="0" applyNumberFormat="1"/>
          </cellXfs>
          <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
        </styleSheet>
        """;

    /// <summary>Writes workbook descriptors and relationships, leaving worksheet data to the caller.</summary>
    /// <param name="archive">The destination package.</param>
    /// <param name="sheets">Worksheets with validated display names in output order.</param>
    /// <param name="typed">Enable temporal cells.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the asynchronous write.</returns>
    internal static async Task WriteAsync(ZipArchive archive, ExcelWorksheet[] sheets, bool typed, CancellationToken cancellationToken)
    {
        var types = new StringBuilder("""
            <?xml version="1.0" encoding="utf-8"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
            <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
            <Default Extension="xml" ContentType="application/xml"/>
            <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
            """);
        var workbook = new StringBuilder("""
            <?xml version="1.0" encoding="utf-8"?>
            <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets>
            """);
        var relations = new StringBuilder("""
            <?xml version="1.0" encoding="utf-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            """);
        for (var index = 0; index < sheets.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var number = (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            _ = types.Append("<Override PartName=\"/xl/worksheets/sheet").Append(number)
                .Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            if (sheets[index].Table is not null)
            {
                _ = types.Append("<Override PartName=\"/xl/tables/table").Append(number)
                    .Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml\"/>");
            }

            _ = workbook.Append("<sheet name=\"").Append(SecurityElement.Escape(sheets[index].Name))
                .Append("\" sheetId=\"").Append(number).Append("\" r:id=\"rId").Append(number).Append("\"/>");
            _ = relations.Append("<Relationship Id=\"rId").Append(number)
                .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet")
                .Append(number).Append(".xml\"/>");
        }

        if (typed)
        {
            _ = types.Append("""<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
            _ = relations.Append("""<Relationship Id="styles" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>""");
            await WritePartAsync(archive, "xl/styles.xml", Styles, cancellationToken).ConfigureAwait(false);
        }

        _ = types.Append("</Types>");
        _ = workbook.Append("</sheets></workbook>");
        _ = relations.Append("</Relationships>");
        await WritePartAsync(archive, "[Content_Types].xml", types.ToString(), cancellationToken).ConfigureAwait(false);
        await WritePartAsync(
            archive,
            "_rels/.rels",
            """
            <?xml version="1.0" encoding="utf-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """,
            cancellationToken).ConfigureAwait(false);
        await WritePartAsync(archive, "xl/workbook.xml", workbook.ToString(), cancellationToken).ConfigureAwait(false);
        await WritePartAsync(archive, "xl/_rels/workbook.xml.rels", relations.ToString(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes a UTF-8 XML package entry.</summary>
    /// <param name="archive">The destination package.</param>
    /// <param name="path">The package entry path.</param>
    /// <param name="xml">The XML content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the asynchronous write.</returns>
    internal static async Task WritePartAsync(ZipArchive archive, string path, string xml, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var entry = archive.CreateEntry(path);
        var stream = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            await stream.WriteAsync(Encoding.UTF8.GetBytes(xml), cancellationToken).ConfigureAwait(false);
        }
    }
}
