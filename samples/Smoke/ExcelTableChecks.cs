// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using System.IO.Compression;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks structured table discovery and data-only reads from an independent XLSX package.</summary>
internal static class ExcelTableChecks
{
    /// <summary>Builds a self-contained workbook and verifies table metadata and header/totals exclusion.</summary>
    /// <returns>Whether structured table metadata and both read paths match expected values.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, "xl/workbook.xml", """
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                  xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="Data" sheetId="1" r:id="r1"/></sheets>
                </workbook>
                """);
            await PartAsync(archive, "xl/_rels/workbook.xml.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                </Relationships>
                """);
            await PartAsync(archive, "xl/worksheets/sheet1.xml", """
                <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                  xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheetData>
                    <row r="2"><c r="B2" t="inlineStr"><is><t>Id</t></is></c><c r="C2" t="inlineStr"><is><t>Value</t></is></c></row>
                    <row r="3"><c r="B3"><v>1</v></c><c r="C3"><v>10</v></c></row>
                    <row r="4"><c r="B4"><v>2</v></c><c r="C4"><v>20</v></c></row>
                    <row r="5"><c r="B5"><v>999</v></c><c r="C5"><v>30</v></c></row>
                  </sheetData><tableParts count="1"><tablePart r:id="table1"/></tableParts>
                </worksheet>
                """);
            await PartAsync(archive, "xl/worksheets/_rels/sheet1.xml.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="table1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/table" Target="../tables/tab.xml"/>
                </Relationships>
                """);
            await PartAsync(archive, "xl/tables/tab.xml", """
                <table xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                  displayName="Sensors" ref="B2:C5" headerRowCount="1" totalsRowCount="1">
                  <tableColumns count="2"><tableColumn name="Id"/><tableColumn name="Value"/></tableColumns>
                </table>
                """);
        }

        stream.Position = 0;
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        if (tables.Count != 1)
        {
            return false;
        }

        var table = tables[0];
        if (!Metadata(table))
        {
            return false;
        }

        stream.Position = 0;
        var raw = await ExcelWorkbook.ReadTableAsync(stream, "sensors", CancellationToken.None).ToArrayAsync();
        stream.Position = 0;
        var typed = await ExcelWorkbook.ReadTableTypedAsync(stream, "SENSORS", CancellationToken.None).ToArrayAsync();
        return Values(raw) && Values(typed) && stream.CanRead;
    }

    /// <summary>Writes an independent XML package part.</summary>
    /// <param name="archive">Writable workbook package.</param>
    /// <param name="path">Part path.</param>
    /// <param name="xml">Complete XML text.</param>
    /// <returns>Part-writing completion.</returns>
    private static async Task PartAsync(ZipArchive archive, string path, string xml)
    {
        await using var output = await archive.CreateEntry(path).OpenAsync(CancellationToken.None);
        await using var writer = new StreamWriter(output);
        await writer.WriteAsync(xml);
    }

    /// <summary>Checks data-only rectangle values without accepting header or totals rows.</summary>
    /// <param name="rows">Materialized table rows.</param>
    /// <returns>Whether the expected data rows were returned.</returns>
    private static bool Values(object?[][] rows)
    {
        const int count = 2;
        const decimal first = 10M;
        const decimal second = 20M;
        return rows.Length == count && rows[0].Length == count && rows[1].Length == count
            && Equals(rows[0][0], 1M) && Equals(rows[0][1], first)
            && Equals(rows[1][0], (decimal)count) && Equals(rows[1][1], second);
    }

    /// <summary>Checks table metadata independently of package construction.</summary>
    /// <param name="table">Discovered table descriptor.</param>
    /// <returns>Whether sheet, rectangle and column metadata match.</returns>
    private static bool Metadata(ExcelTable table)
    {
        const int columnCount = 2;
        return table.Name == "Sensors" && table.SheetName == "Data" && table.Reference == "B2:C5"
            && table.HeaderRowCount == 1 && table.TotalsRowCount == 1 && table.Columns.Count == columnCount
            && table.Columns[0] == "Id" && table.Columns[1] == "Value";
    }
}
#endif
