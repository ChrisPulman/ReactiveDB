// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks worksheet discovery and physical rows across multiple sheets.</summary>
public sealed class ExcelSheetRoundTripTests
{
    /// <summary>Sheet name with XML-sensitive characters and Unicode.</summary>
    private const string FirstName = "Report & \"北\" <x>";

    /// <summary>Sheet with no physical rows.</summary>
    private const string EmptyName = "Empty";

    /// <summary>Second nonempty worksheet name.</summary>
    private const string LastName = "Résumé & €";

    /// <summary>Round-trips ordered names, sparse rows, physical blanks and empty sheets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleSheets()
    {
        const int sheetCount = 3;
        const int lastIndex = 2;
        object?[][] first = [["left", null, "right"], [], [null, null], ["tail", null]];
        object?[][] last = [["other"], [null, "最後"]];
        ExcelWorksheet[] sheets =
        [
            new(FirstName, first.ToAsyncEnumerable()),
            new(EmptyName, AsyncEnumerable.Empty<object?[]>()),
            new(LastName, last.ToAsyncEnumerable()),
        ];
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None);
        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var names = await ExcelWorkbook.ReadSheetNamesAsync(stream, CancellationToken.None);
        await Assert.That(names.Count).IsEqualTo(sheetCount);
        await Assert.That(names[0]).IsEqualTo(FirstName);
        await Assert.That(names[1]).IsEqualTo(EmptyName);
        await Assert.That(names[lastIndex]).IsEqualTo(LastName);

        stream.Position = 0;
        await CheckRowsAsync(await ExcelWorkbook.ReadAsync(stream, FirstName).ToArrayAsync(), first);
        stream.Position = 0;
        await CheckRowsAsync(await ExcelWorkbook.ReadAsync(stream, EmptyName).ToArrayAsync(), []);
        stream.Position = 0;
        await CheckRowsAsync(await ExcelWorkbook.ReadAsync(stream, LastName).ToArrayAsync(), last);
        stream.Position = 0;
        await CheckRowsAsync(await ExcelWorkbook.ReadAsync(stream).ToArrayAsync(), first);

        stream.Position = 0;
        var all = await ExcelWorkbook.ReadAllAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(all.Length).IsEqualTo(first.Length + last.Length);
        for (var index = 0; index < all.Length; index++)
        {
            var isFirst = index < first.Length;
            await Assert.That(all[index].SheetName).IsEqualTo(isFirst ? FirstName : LastName);
            await CheckRowAsync(all[index].Values, isFirst ? first[index] : last[index - first.Length]);
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Reads shared strings and sparse physical rows across independently assembled sheets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharedStringsAndBlankRows()
    {
        const int expectedRows = 3;
        const int lastIndex = 2;
        const string alpha = "Alpha & Beta";
        const string omega = "Ω";
        const string value = "same & café";
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, "xl/workbook.xml", "<workbook xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main' "
                + "xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'><sheets>"
                + "<sheet name='Alpha &amp; Beta' sheetId='1' r:id='r1'/><sheet name='Ω' sheetId='2' r:id='r2'/></sheets></workbook>");
            await PartAsync(archive, "xl/_rels/workbook.xml.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>"
                + "<Relationship Id='r1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet' Target='worksheets/sheet1.xml'/>"
                + "<Relationship Id='r2' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet' Target='worksheets/sheet2.xml'/></Relationships>");
            await PartAsync(archive, "xl/sharedStrings.xml", "<sst><si><t>same &amp; café</t></si></sst>");
            await PartAsync(archive, "xl/worksheets/sheet1.xml", "<worksheet><sheetData><row><c r='C1' t='s'><v>0</v></c></row><row/></sheetData></worksheet>");
            await PartAsync(archive, "xl/worksheets/sheet2.xml", "<worksheet><sheetData><row><c r='B1' t='s'><v>0</v></c></row></sheetData></worksheet>");
        }

        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadAllAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0].SheetName).IsEqualTo(alpha);
        await CheckRowAsync(rows[0].Values, [null, null, value]);
        await Assert.That(rows[1].SheetName).IsEqualTo(alpha);
        await CheckRowAsync(rows[1].Values, []);
        await Assert.That(rows[lastIndex].SheetName).IsEqualTo(omega);
        await CheckRowAsync(rows[lastIndex].Values, [null, value]);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Compares each physical row and its cells in order.</summary>
    /// <param name="actual">Read rows.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRowsAsync(object?[][] actual, object?[][] expected)
    {
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await CheckRowAsync(actual[index], expected[index]);
        }
    }

    /// <summary>Compares a row, preserving empty and trailing null cells.</summary>
    /// <param name="actual">Read cells.</param>
    /// <param name="expected">Expected cells.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRowAsync(object?[] actual, object?[] expected)
    {
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Writes one XML part to a workbook archive.</summary>
    /// <param name="archive">Workbook ZIP archive.</param>
    /// <param name="name">Part path.</param>
    /// <param name="xml">Part contents.</param>
    /// <returns>Test completion.</returns>
    private static async Task PartAsync(ZipArchive archive, string name, string xml)
    {
        await using var part = await archive.CreateEntry(name).OpenAsync(CancellationToken.None);
        await using var writer = new StreamWriter(part);
        await writer.WriteAsync(xml);
    }
}
