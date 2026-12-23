// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml;

namespace ReactiveDB.Tests;

/// <summary>Checks lazy discovery and worksheet row reading.</summary>
public sealed class ExcelSheetLazyTests
{
    /// <summary>First worksheet name.</summary>
    private const string First = "First";

    /// <summary>Second worksheet name.</summary>
    private const string Second = "Second";

    /// <summary>Expected worksheet count.</summary>
    private const int SheetCount = 2;

    /// <summary>Workbook metadata describing two worksheets.</summary>
    private const string Workbook = """
        <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
          <sheets><sheet name="First" sheetId="1" r:id="r1"/><sheet name="Second" sheetId="2" r:id="r2"/></sheets>
        </workbook>
        """;

    /// <summary>Relationships to both worksheet parts.</summary>
    private const string Relationships = """
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
          <Relationship Id="r1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
          <Relationship Id="r2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet2.xml"/>
        </Relationships>
        """;

    /// <summary>Discovery reads metadata without parsing the malformed later worksheet.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DiscoveryDoesNotParseWorksheetXml()
    {
        await using var stream = await CreateAsync();
        var names = await ExcelWorkbook.ReadSheetNamesAsync(stream, CancellationToken.None);
        await Assert.That(names.Count).IsEqualTo(SheetCount);
        await Assert.That(names[0]).IsEqualTo(First);
        await Assert.That(names[1]).IsEqualTo(Second);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rows from both sheets arrive before malformed later XML is evaluated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadingFailsOnlyAfterEarlierRows()
    {
        await using var stream = await CreateAsync();
        await using (var cursor = ExcelWorkbook.ReadAllAsync(stream, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.SheetName).IsEqualTo(First);
            await Assert.That(cursor.Current.Values[0]).IsEqualTo("alpha");
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.SheetName).IsEqualTo(Second);
            await Assert.That(cursor.Current.Values[0]).IsEqualTo("beta");
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<XmlException>();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Disposing after the first row never parses the later bad worksheet.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposalLeavesLaterWorksheetUnread()
    {
        await using var stream = await CreateAsync();
        await using (var cursor = ExcelWorkbook.ReadAllAsync(stream, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current.SheetName).IsEqualTo(First);
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var names = await ExcelWorkbook.ReadSheetNamesAsync(stream, CancellationToken.None);
        await Assert.That(names.Count).IsEqualTo(SheetCount);
    }

    /// <summary>Creates a workbook with valid metadata and malformed XML after a valid second-sheet row.</summary>
    /// <returns>A stream positioned at the beginning of the package.</returns>
    private static async Task<MemoryStream> CreateAsync()
    {
        var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, "xl/workbook.xml", Workbook);
            await PartAsync(archive, "xl/_rels/workbook.xml.rels", Relationships);
            await PartAsync(archive, "xl/worksheets/sheet1.xml", "<worksheet><sheetData><row><c t='inlineStr'><is><t>alpha</t></is></c></row></sheetData></worksheet>");
            await PartAsync(archive, "xl/worksheets/sheet2.xml", "<worksheet><sheetData><row><c t='inlineStr'><is><t>beta</t></is></c></row><broken></wrong></sheetData></worksheet>");
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>Writes an XML package part.</summary>
    /// <param name="archive">Destination archive.</param>
    /// <param name="name">Part name.</param>
    /// <param name="xml">XML contents.</param>
    /// <returns>Test completion.</returns>
    private static async Task PartAsync(ZipArchive archive, string name, string xml)
    {
        await using var output = await archive.CreateEntry(name).OpenAsync(CancellationToken.None);
        await using var writer = new StreamWriter(output);
        await writer.WriteAsync(xml);
    }
}
