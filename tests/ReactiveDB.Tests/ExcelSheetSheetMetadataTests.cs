// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks complete workbook sheet metadata validation before reading data.</summary>
public sealed class ExcelSheetSheetMetadataTests
{
    /// <summary>A valid first worksheet declaration.</summary>
    private const string FirstSheet = "<sheet name='Data' sheetId='1' r:id='r1'/>";

    /// <summary>Rejects malformed later sheet declarations before returning the first row.</summary>
    /// <param name="laterSheet">Second sheet XML.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("<sheet sheetId='2' r:id='r2'/>")]
    [Arguments("<sheet name='' sheetId='2' r:id='r2'/>")]
    [Arguments("<sheet name='Data' sheetId='2' r:id='r2'/>")]
    [Arguments("<sheet name='data' sheetId='2' r:id='r2'/>")]
    [Arguments("<sheet name='Other' sheetId='2'/>")]
    [Arguments("<sheet name='Other' sheetId='2' r:id=''/>")]
    [Arguments("<sheet name='Other' sheetId='2' r:id='r1'/>")]
    [Arguments("<sheet name='Other' sheetId='2' r:id='r2' xmlns:x='urn:other' x:id='r2'/>")]
    public async Task InvalidLaterSheetFailsBeforeFirstRow(string laterSheet)
    {
        await using var stream = await CreateAsync(FirstSheet + laterSheet);
        await Assert.That(async () => await ExcelWorkbook.ReadSheetNamesAsync(stream)).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        await Assert.That(async () => await ExcelWorkbook.ReadAllAsync(stream).FirstAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Accepts valid metadata and reads the first physical row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidSheetReadsFirstRow()
    {
        await using var stream = await CreateAsync(FirstSheet);
        var names = await ExcelWorkbook.ReadSheetNamesAsync(stream);
        await Assert.That(names.Count).IsEqualTo(1);
        await Assert.That(names[0]).IsEqualTo("Data");
        stream.Position = 0;
        var row = await ExcelWorkbook.ReadAllAsync(stream).FirstAsync();
        await Assert.That(row.SheetName).IsEqualTo("Data");
        await Assert.That(row.Values[0]).IsEqualTo("first");
    }

    /// <summary>An empty sheet list produces no names or rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyWorkbook()
    {
        await using var stream = await CreateAsync(string.Empty);
        var names = await ExcelWorkbook.ReadSheetNamesAsync(stream);
        await Assert.That(names.Count).IsEqualTo(0);
        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadAllAsync(stream).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Creates independent workbook XML and a valid first worksheet.</summary>
    /// <param name="sheets">Sheet elements.</param>
    /// <returns>A workbook stream positioned at the start.</returns>
    private static async Task<MemoryStream> CreateAsync(string sheets)
    {
        var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, "xl/workbook.xml", $"<workbook xmlns:r='urn:relationships'><sheets>{sheets}</sheets></workbook>");
            await PartAsync(archive, "xl/_rels/workbook.xml.rels", "<Relationships>"
                + "<Relationship Id='r1' Target='worksheets/sheet1.xml'/>"
                + "<Relationship Id='r2' Target='worksheets/sheet2.xml'/></Relationships>");
            await PartAsync(archive, "xl/worksheets/sheet1.xml", "<worksheet><sheetData><row><c t='inlineStr'><is><t>first</t></is></c></row></sheetData></worksheet>");
            await PartAsync(archive, "xl/worksheets/sheet2.xml", "<worksheet><sheetData/></worksheet>");
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>Writes one XML part into the workbook archive.</summary>
    /// <param name="archive">Destination archive.</param>
    /// <param name="name">Part path.</param>
    /// <param name="xml">XML content.</param>
    /// <returns>Test fixture completion.</returns>
    private static async Task PartAsync(ZipArchive archive, string name, string xml)
    {
        await using var stream = await archive.CreateEntry(name).OpenAsync(CancellationToken.None);
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(xml);
    }
}
