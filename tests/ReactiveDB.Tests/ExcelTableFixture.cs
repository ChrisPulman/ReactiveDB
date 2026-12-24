// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Builds small XLSX packages containing an independent structured table.</summary>
internal static class ExcelTableFixture
{
    /// <summary>Default table metadata with one header and one totals row.</summary>
    private const string DefaultTable = """
        <table displayName="Sensors" ref="B2:C5" headerRowCount="1" totalsRowCount="1">
          <tableColumns count="2"><tableColumn name="Id"/><tableColumn name="Value"/></tableColumns>
        </table>
        """;

    /// <summary>Default physical rows, including table headers and totals.</summary>
    private const string DefaultRows = """
        <row r="2"><c r="B2" t="inlineStr"><is><t>Id</t></is></c><c r="C2" t="inlineStr"><is><t>Value</t></is></c></row>
        <row r="3"><c r="B3"><v>1</v></c><c r="C3"><v>10</v></c></row>
        <row r="4"><c r="B4"><v>2</v></c><c r="C4"><v>20</v></c></row>
        <row r="5"><c r="B5" t="inlineStr"><is><t>Total</t></is></c><c r="C5"><v>30</v></c></row>
        """;

    /// <summary>Default worksheet table reference.</summary>
    private const string DefaultParts = """<tableParts count="1"><tablePart id="r1"/></tableParts>""";

    /// <summary>Default worksheet relationship to the table part.</summary>
    private const string DefaultRelationships = """
        <Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/table" Target="../tables/tab.xml"/>
        """;

    /// <summary>Creates one worksheet with configurable table metadata and package parts.</summary>
    /// <param name="table">Full table XML, or null for the default table.</param>
    /// <param name="rows">Worksheet sheetData contents, or null for the default rows.</param>
    /// <param name="parts">Full tableParts element, or null for the default reference.</param>
    /// <param name="relationships">Worksheet relationship elements, or null for the default relationship.</param>
    /// <param name="styles">Optional full styles XML.</param>
    /// <param name="sharedStrings">Optional full shared strings XML.</param>
    /// <returns>A readable package positioned at the beginning.</returns>
    internal static MemoryStream Create(
        string? table = null,
        string? rows = null,
        string? parts = null,
        string? relationships = null,
        string? styles = null,
        string? sharedStrings = null)
    {
        var entries = new List<(string Path, string Xml)>
        {
            ("xl/workbook.xml", """
                <workbook xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="Data" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """),
            ("xl/_rels/workbook.xml.rels", """
                <Relationships><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>
                """),
            ("xl/worksheets/sheet1.xml", $$"""
                <worksheet xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheetData>{{rows ?? DefaultRows}}</sheetData>{{parts ?? DefaultParts}}
                </worksheet>
                """),
            ("xl/worksheets/_rels/sheet1.xml.rels", $$"""<Relationships>{{relationships ?? DefaultRelationships}}</Relationships>"""),
            ("xl/tables/tab.xml", table ?? DefaultTable),
        };
        if (styles is not null)
        {
            entries.Add(("xl/styles.xml", styles));
        }

        if (sharedStrings is not null)
        {
            entries.Add(("xl/sharedStrings.xml", sharedStrings));
        }

        return Package([.. entries]);
    }

    /// <summary>Creates a package containing exactly the specified XML entries.</summary>
    /// <param name="entries">ZIP paths and XML contents.</param>
    /// <returns>A readable package positioned at the beginning.</returns>
    internal static MemoryStream Package(params (string Path, string Xml)[] entries)
    {
        var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, xml) in entries)
            {
                var entry = archive.CreateEntry(path);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(xml);
            }
        }

        output.Position = 0;
        return output;
    }
}
