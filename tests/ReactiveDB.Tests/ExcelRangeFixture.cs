// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Builds small independently authored workbooks for range-reading tests.</summary>
internal static class ExcelRangeFixture
{
    /// <summary>Creates a workbook containing the supplied physical worksheet rows.</summary>
    /// <param name="sheetData">Raw XML row elements to put in the sheet data.</param>
    /// <returns>A readable workbook stream positioned at its start.</returns>
    internal static MemoryStream Create(string sheetData)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Part(archive, "[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                </Types>
                """);
            Part(archive, "_rels/.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);
            Part(archive, "xl/workbook.xml", "<workbook xmlns:r='urn:relationships'><sheets><sheet name='Data' r:id='r1'/></sheets></workbook>");
            Part(archive, "xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='r1' Target='worksheets/sheet1.xml'/></Relationships>");
            Part(archive, "xl/worksheets/sheet1.xml", $"<worksheet><sheetData>{sheetData}</sheetData></worksheet>");
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>Writes one fixture package part.</summary>
    /// <param name="archive">Workbook package.</param>
    /// <param name="name">Part path.</param>
    /// <param name="xml">XML content.</param>
    private static void Part(ZipArchive archive, string name, string xml)
    {
        using var output = archive.CreateEntry(name).Open();
        using var writer = new StreamWriter(output);
        writer.Write(xml);
    }
}
