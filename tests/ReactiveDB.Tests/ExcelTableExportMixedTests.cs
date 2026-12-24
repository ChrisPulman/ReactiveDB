// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB.Tests;

/// <summary>Checks mixed ordinary and table worksheets through export and import.</summary>
public sealed class ExcelTableExportMixedTests
{
    /// <summary>First table name.</summary>
    private const string FirstTable = "Sensors";

    /// <summary>Second table name.</summary>
    private const string SecondTable = "Readings";

    /// <summary>First table worksheet name.</summary>
    private const string FirstSheet = "Measurements";

    /// <summary>Second table worksheet name.</summary>
    private const string SecondSheet = "Details";

    /// <summary>Number of worksheets.</summary>
    private const int SheetCount = 5;

    /// <summary>Second worksheet ordinal.</summary>
    private const int FirstOrdinal = 2;

    /// <summary>Fourth worksheet ordinal.</summary>
    private const int SecondOrdinal = 4;

    /// <summary>Number of table columns.</summary>
    private const int ColumnCount = 2;

    /// <summary>Numeric value in the second table.</summary>
    private const decimal Measurement = 7M;

    /// <summary>Identifier in the second row.</summary>
    private const decimal SecondId = 2M;

    /// <summary>Spreadsheet namespace.</summary>
    private static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>Worksheet relationship namespace.</summary>
    private static readonly XNamespace DocumentRelations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Package relationship namespace.</summary>
    private static readonly XNamespace PackageRelations = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Interleaved worksheets retain sheet order, table data and sheet-ordinal table IDs.</summary>
    /// <param name="typed">Whether to use the typed writer and reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InterleavedSheetsRoundTrip(bool typed)
    {
        object?[][] first = [[1M, "alpha"], [SecondId, null]];
        object?[][] second = [[true, Measurement]];
        ExcelWorksheet[] sheets =
        [
            new("Before", Rows(["before"])),
            new(FirstSheet, first.ToAsyncEnumerable()) { Table = new(FirstTable, ["Id", "Label"]) },
            new("Between", Rows(["between"])),
            new(SecondSheet, second.ToAsyncEnumerable()) { Table = new(SecondTable, ["Flag", "Amount"]) },
            new("After", Rows(["after"])),
        ];
        await using var stream = new MemoryStream();
        if (typed)
        {
            await ExcelWorkbook.WriteSheetsTypedAsync(stream, sheets, CancellationToken.None);
        }
        else
        {
            await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None);
        }

        stream.Position = 0;
        var names = await ExcelWorkbook.ReadSheetNamesAsync(stream, CancellationToken.None);
        await Assert.That(names.Count).IsEqualTo(SheetCount);
        for (var index = 0; index < sheets.Length; index++)
        {
            await Assert.That(names[index]).IsEqualTo(sheets[index].Name);
        }

        await AssertTablesAsync(stream);
        await AssertTableRowsAsync(stream, FirstTable, typed, first);
        await AssertTableRowsAsync(stream, SecondTable, typed, second);
        await AssertPlainSheetAsync(stream, "Before", "before", typed);
        await AssertPlainSheetAsync(stream, "Between", "between", typed);
        await AssertPlainSheetAsync(stream, "After", "after", typed);
        await AssertPackageAsync(stream);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks the discovered table order, ownership and generated ranges.</summary>
    /// <param name="stream">Written workbook.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertTablesAsync(MemoryStream stream)
    {
        stream.Position = 0;
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(ColumnCount);
        await Assert.That(tables[0].Name).IsEqualTo(FirstTable);
        await Assert.That(tables[0].SheetName).IsEqualTo(FirstSheet);
        await Assert.That(tables[0].Reference).IsEqualTo("A1:B3");
        await Assert.That(tables[0].Columns.Count).IsEqualTo(ColumnCount);
        await Assert.That(tables[0].Columns[0]).IsEqualTo("Id");
        await Assert.That(tables[0].Columns[1]).IsEqualTo("Label");
        await Assert.That(tables[1].Name).IsEqualTo(SecondTable);
        await Assert.That(tables[1].SheetName).IsEqualTo(SecondSheet);
        await Assert.That(tables[1].Reference).IsEqualTo("A1:B2");
        await Assert.That(tables[1].Columns.Count).IsEqualTo(ColumnCount);
        await Assert.That(tables[1].Columns[0]).IsEqualTo("Flag");
        await Assert.That(tables[1].Columns[1]).IsEqualTo("Amount");
    }

    /// <summary>Checks table data without generated header rows.</summary>
    /// <param name="stream">Written workbook.</param>
    /// <param name="name">Table name.</param>
    /// <param name="typed">Whether to use typed reading.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertTableRowsAsync(MemoryStream stream, string name, bool typed, object?[][] expected)
    {
        stream.Position = 0;
        var rows = typed ? ExcelWorkbook.ReadTableTypedAsync(stream, name, CancellationToken.None) : ExcelWorkbook.ReadTableAsync(stream, name, CancellationToken.None);
        var actual = await rows.ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var row = 0; row < expected.Length; row++)
        {
            await Assert.That(actual[row].Length).IsEqualTo(ColumnCount);
            for (var column = 0; column < ColumnCount; column++)
            {
                await Assert.That(actual[row][column]).IsEqualTo(expected[row][column]);
            }
        }
    }

    /// <summary>Checks that an ordinary worksheet retains its own data.</summary>
    /// <param name="stream">Written workbook.</param>
    /// <param name="sheet">Worksheet name.</param>
    /// <param name="value">Expected cell.</param>
    /// <param name="typed">Whether to use typed reading.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertPlainSheetAsync(MemoryStream stream, string sheet, string value, bool typed)
    {
        stream.Position = 0;
        var rows = typed ? ExcelWorkbook.ReadTypedAsync(stream, sheet, CancellationToken.None) : ExcelWorkbook.ReadAsync(stream, sheet, CancellationToken.None);
        var actual = await rows.ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(1);
        await Assert.That(actual[0].Length).IsEqualTo(1);
        await Assert.That(actual[0][0]).IsEqualTo(value);
    }

    /// <summary>Checks table parts and sheet relationships independently of the workbook reader.</summary>
    /// <param name="stream">Written workbook.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertPackageAsync(MemoryStream stream)
    {
        stream.Position = 0;
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        await Assert.That(archive.GetEntry("xl/tables/table1.xml")).IsNull();
        await Assert.That(archive.GetEntry("xl/tables/table3.xml")).IsNull();
        await Assert.That(archive.GetEntry("xl/tables/table5.xml")).IsNull();
        await AssertTablePartAsync(archive, FirstOrdinal, FirstTable, "A1:B3");
        await AssertTablePartAsync(archive, SecondOrdinal, SecondTable, "A1:B2");
    }

    /// <summary>Checks a table part and the relationship from its matching worksheet.</summary>
    /// <param name="archive">Workbook package.</param>
    /// <param name="ordinal">One-based sheet and table ordinal.</param>
    /// <param name="name">Table display name.</param>
    /// <param name="reference">Generated table range.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertTablePartAsync(ZipArchive archive, int ordinal, string name, string reference)
    {
        var number = ordinal.ToString(CultureInfo.InvariantCulture);
        var table = ReadPart(archive, $"xl/tables/table{number}.xml");
        await Assert.That((string?)table.Attribute("id")).IsEqualTo(number);
        await Assert.That((string?)table.Attribute("displayName")).IsEqualTo(name);
        await Assert.That((string?)table.Attribute("ref")).IsEqualTo(reference);
        var sheet = ReadPart(archive, $"xl/worksheets/sheet{number}.xml");
        var tablePart = sheet.Element(Spreadsheet + "tableParts")?.Element(Spreadsheet + "tablePart");
        await Assert.That((string?)tablePart?.Attribute(DocumentRelations + "id")).IsEqualTo("rId1");
        var relations = ReadPart(archive, $"xl/worksheets/_rels/sheet{number}.xml.rels");
        var relation = relations.Element(PackageRelations + "Relationship");
        await Assert.That((string?)relation?.Attribute("Id")).IsEqualTo("rId1");
        await Assert.That((string?)relation?.Attribute("Target")).IsEqualTo($"../tables/table{number}.xml");
    }

    /// <summary>Reads an XML package part.</summary>
    /// <param name="archive">Workbook package.</param>
    /// <param name="path">Part path.</param>
    /// <returns>Root XML element.</returns>
    /// <exception cref="InvalidDataException">The part or its XML root is missing.</exception>
    private static XElement ReadPart(ZipArchive archive, string path)
    {
        using var part = (archive.GetEntry(path) ?? throw new InvalidDataException($"Missing part: {path}")).Open();
        return XDocument.Load(part).Root ?? throw new InvalidDataException($"Missing XML root: {path}");
    }

    /// <summary>Creates a single-row asynchronous worksheet source.</summary>
    /// <param name="row">Worksheet row.</param>
    /// <returns>Asynchronous row source.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<object?[]> Rows(object?[] row) => new[] { row }.ToAsyncEnumerable();
}
