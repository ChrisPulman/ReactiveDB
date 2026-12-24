// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures structured-table discovery and streaming over a generated workbook.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Excel structured table discovery and streaming")]
public class ExcelTableBenchmarks
{
    /// <summary>Number of table data rows.</summary>
    private const int RowCount = 4096;

    /// <summary>Number of table columns.</summary>
    private const int ColumnCount = 2;

    /// <summary>Number of header and totals rows.</summary>
    private const int NonDataRows = 2;

    /// <summary>Multiplier used for the second column.</summary>
    private const int ValueMultiplier = 2;

    /// <summary>Name of the single table.</summary>
    private const string TableName = "Sensors";

    /// <summary>Prebuilt workbook bytes, created outside measurement.</summary>
    private byte[] _workbook = [];

    /// <summary>Builds the workbook and verifies table metadata and streamed values.</summary>
    /// <returns>Fixture preparation completion.</returns>
    /// <exception cref="InvalidOperationException">Table metadata or values do not match the fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _workbook = BuildWorkbook();
        await using var stream = new MemoryStream(_workbook, writable: false);
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        if (tables.Count != 1 || !IsExpectedTable(tables[0]))
        {
            throw new InvalidOperationException("Unexpected Excel table metadata.");
        }

        var actual = await StreamRowsAsync();
        var expectedSum = ((long)RowCount * (RowCount + 1)) / ValueMultiplier;
        if (actual.Count != RowCount || actual.IdSum != expectedSum || actual.ValueSum != expectedSum * ValueMultiplier)
        {
            throw new InvalidOperationException("Unexpected Excel table rows or checksum.");
        }
    }

    /// <summary>Discovers the structured table metadata in the generated workbook.</summary>
    /// <returns>Number of discovered tables.</returns>
    [Benchmark]
    public async Task<int> DiscoverAsync()
    {
        await using var stream = new MemoryStream(_workbook, writable: false);
        return (await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None)).Count;
    }

    /// <summary>Streams data rows while excluding the header and totals row.</summary>
    /// <returns>Record count and checksums for both columns.</returns>
    /// <exception cref="InvalidOperationException">A row has an unexpected width.</exception>
    [Benchmark]
    public async Task<(int Count, long IdSum, long ValueSum)> StreamRowsAsync()
    {
        var count = 0;
        long ids = 0;
        long values = 0;
        await using var stream = new MemoryStream(_workbook, writable: false);
        await foreach (var row in ExcelWorkbook.ReadTableAsync(stream, TableName, CancellationToken.None))
        {
            if (row.Length != ColumnCount)
            {
                throw new InvalidOperationException("Unexpected Excel table row width.");
            }

            count++;
            ids += Convert.ToInt64(row[0], CultureInfo.InvariantCulture);
            values += Convert.ToInt64(row[1], CultureInfo.InvariantCulture);
        }

        return (count, ids, values);
    }

    /// <summary>Checks the generated table's discovered metadata.</summary>
    /// <param name="table">Discovered table.</param>
    /// <returns>Whether the metadata matches the generated workbook.</returns>
    private static bool IsExpectedTable(ExcelTable table) =>
        table.Name == TableName && table.SheetName == "Data" && table.Reference == $"A1:B{RowCount + NonDataRows}"
        && table.Columns.Count == ColumnCount && table.Columns[0] == "Id" && table.Columns[1] == "Value"
        && table.HeaderRowCount == 1 && table.TotalsRowCount == 1;

    /// <summary>Creates one worksheet and one related structured table using framework ZIP APIs.</summary>
    /// <returns>Complete workbook bytes.</returns>
    private static byte[] BuildWorkbook()
    {
        const string relationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "xl/workbook.xml", $"""
                <workbook xmlns:r='{relationshipNamespace}'>
                <sheets><sheet name='Data' r:id='sheet1'/></sheets></workbook>
                """);
            Add(archive, "xl/_rels/workbook.xml.rels", $"""
                <Relationships>
                <Relationship Id='sheet1' Type='{relationshipNamespace}/worksheet' Target='worksheets/sheet1.xml'/>
                </Relationships>
                """);
            Add(archive, "xl/worksheets/_rels/sheet1.xml.rels", $"""
                <Relationships>
                <Relationship Id='table1' Type='{relationshipNamespace}/table' Target='../tables/table1.xml'/>
                </Relationships>
                """);
            Add(archive, "xl/tables/table1.xml", $"<table displayName='{TableName}' ref='A1:B{RowCount + NonDataRows}' "
                + "headerRowCount='1' totalsRowCount='1'><tableColumns count='2'>"
                + "<tableColumn name='Id'/><tableColumn name='Value'/></tableColumns></table>");
            var sheet = new StringBuilder("<worksheet><sheetData><row r='1'>"
                + "<c r='A1' t='inlineStr'><is><t>Id</t></is></c>"
                + "<c r='B1' t='inlineStr'><is><t>Value</t></is></c></row>");
            for (var value = 1; value <= RowCount; value++)
            {
                var row = (value + 1).ToString(CultureInfo.InvariantCulture);
                _ = sheet.Append("<row r='").Append(row).Append("'><c r='A").Append(row).Append("'><v>")
                    .Append(value.ToString(CultureInfo.InvariantCulture)).Append("</v></c><c r='B").Append(row)
                    .Append("'><v>").Append((value * ValueMultiplier).ToString(CultureInfo.InvariantCulture))
                    .Append("</v></c></row>");
            }

            var totalsRow = (RowCount + NonDataRows).ToString(CultureInfo.InvariantCulture);
            _ = sheet.Append("<row r='").Append(totalsRow).Append("'><c r='A").Append(totalsRow)
                .Append("'><v>0</v></c></row></sheetData><tableParts count='1'><tablePart id='table1'/>")
                .Append("</tableParts></worksheet>");
            Add(archive, "xl/worksheets/sheet1.xml", sheet.ToString());
        }

        return output.ToArray();
    }

    /// <summary>Writes one UTF-8 XML entry to the generated ZIP archive.</summary>
    /// <param name="archive">Destination archive.</param>
    /// <param name="name">Package part path.</param>
    /// <param name="xml">XML content.</param>
    private static void Add(ZipArchive archive, string name, string xml)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(xml);
    }
}
