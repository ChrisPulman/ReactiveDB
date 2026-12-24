// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Builds an independently authored workbook with defined names.</summary>
internal static class ExcelDefinedFixture
{
    /// <summary>Creates a two-sheet workbook containing supplied defined-name elements.</summary>
    /// <param name="names">Raw XML inside the defined names element.</param>
    /// <param name="root">Root element of the workbook part.</param>
    /// <returns>A readable workbook stream positioned at its start.</returns>
    internal static MemoryStream Create(string names, string root = "workbook")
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
                <Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                </Types>
                """);
            Part(archive, "_rels/.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);
            Part(archive, "xl/workbook.xml", $"<{root} xmlns='urn:sheet' xmlns:r='urn:relationships'><sheets>"
                + "<sheet name='Data' r:id='r1'/><sheet name='O&apos;Brien 2' r:id='r2'/></sheets>"
                + $"<definedNames>{names}</definedNames></{root}>");
            Part(archive, "xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='r1' Target='worksheets/sheet1.xml'/>"
                + "<Relationship Id='r2' Target='worksheets/sheet2.xml'/></Relationships>");
            Part(archive, "xl/worksheets/sheet1.xml", "<worksheet xmlns='urn:sheet'><sheetData>"
                + "<row r='1'><c r='A1'><v>11</v></c><c r='B1'><v>12</v></c></row>"
                + "<row r='2'><c r='A2'><v>21</v></c><c r='B2'><v>22</v></c></row>"
                + "</sheetData></worksheet>");
            Part(archive, "xl/worksheets/sheet2.xml", "<worksheet xmlns='urn:sheet'><sheetData>"
                + "<row r='1'><c r='A1'><v>99</v></c></row></sheetData></worksheet>");
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>Writes a fixture package part.</summary>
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
