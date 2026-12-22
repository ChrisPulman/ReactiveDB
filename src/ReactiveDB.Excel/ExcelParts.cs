// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Security;
using System.Text;

namespace ReactiveDB;

/// <summary>Writes the package metadata for a single worksheet workbook.</summary>
internal static class ExcelParts
{
    /// <summary>Writes the workbook parts, leaving worksheet data to the caller.</summary>
    /// <param name="archive">The destination package.</param>
    /// <param name="sheetName">The worksheet display name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the asynchronous write.</returns>
    internal static async Task WriteAsync(ZipArchive archive, string sheetName, CancellationToken cancellationToken)
    {
        await WritePartAsync(
            archive,
            "[Content_Types].xml",
            """
            <?xml version="1.0" encoding="utf-8"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
            <Default Extension="rels"
                ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
            <Default Extension="xml"
                ContentType="application/xml"/>
            <Override PartName="/xl/workbook.xml"
                ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
            <Override PartName="/xl/worksheets/sheet1.xml"
                ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
            </Types>
            """,
            cancellationToken).ConfigureAwait(false);
        await WritePartAsync(
            archive,
            "_rels/.rels",
            """
            <?xml version="1.0" encoding="utf-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1"
                Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"
                Target="xl/workbook.xml"/>
            </Relationships>
            """,
            cancellationToken).ConfigureAwait(false);
        await WritePartAsync(
            archive,
            "xl/workbook.xml",
            $"""
            <?xml version="1.0" encoding="utf-8"?>
            <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
            <sheets>
            <sheet name="{SecurityElement.Escape(sheetName)}" sheetId="1" r:id="rId1"/>
            </sheets>
            </workbook>
            """,
            cancellationToken).ConfigureAwait(false);
        await WritePartAsync(
            archive,
            "xl/_rels/workbook.xml.rels",
            """
            <?xml version="1.0" encoding="utf-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1"
                Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"
                Target="worksheets/sheet1.xml"/>
            </Relationships>
            """,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes a UTF-8 XML package entry.</summary>
    /// <param name="archive">The destination package.</param>
    /// <param name="path">The package entry path.</param>
    /// <param name="xml">The XML content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task representing the asynchronous write.</returns>
    private static async Task WritePartAsync(ZipArchive archive, string path, string xml, CancellationToken cancellationToken)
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
