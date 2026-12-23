// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks workbook-order discovery using independently authored package parts.</summary>
public sealed class ExcelSheetDiscoveryTests
{
    /// <summary>First worksheet name.</summary>
    private const string FirstName = "Alpha";

    /// <summary>Empty worksheet name.</summary>
    private const string EmptyName = "Empty";

    /// <summary>Final worksheet name.</summary>
    private const string LastName = "Omega";

    /// <summary>Expected number of physical rows across nonempty sheets.</summary>
    private const int RowCount = 4;

    /// <summary>Index of the third physical row.</summary>
    private const int Third = 2;

    /// <summary>Index of the fourth physical row.</summary>
    private const int Fourth = 3;

    /// <summary>Numeric value in the final worksheet.</summary>
    private const decimal Number = 7M;

    /// <summary>Reads workbook order rather than relationship or archive-entry order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DiscoversAndReadsAllInWorkbookOrder()
    {
        await using var stream = await WorkbookAsync("/xl/worksheets/z.xml");
        var names = await ExcelWorkbook.ReadSheetNamesAsync(stream);
        await Assert.That(names).IsEquivalentTo([FirstName, EmptyName, LastName], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(stream.CanRead).IsTrue();

        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadAllAsync(stream).ToArrayAsync();
        object?[] firstValues = ["north wind", null, true];
        object?[] thirdValues = [null, "end"];
        object?[] fourthValues = [null, "inline", Number];
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0].SheetName).IsEqualTo(FirstName);
        await Assert.That(rows[0].Values).IsEquivalentTo(firstValues, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(rows[1].SheetName).IsEqualTo(FirstName);
        await Assert.That(rows[1].Values).IsEmpty();
        await Assert.That(rows[Third].SheetName).IsEqualTo(FirstName);
        await Assert.That(rows[Third].Values).IsEquivalentTo(thirdValues, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(rows[Fourth].SheetName).IsEqualTo(LastName);
        await Assert.That(rows[Fourth].Values).IsEquivalentTo(fourthValues, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(stream.CanRead).IsTrue();

        stream.Position = 0;
        var first = await ExcelWorkbook.ReadAsync(stream).ToArrayAsync();
        await Assert.That(first.Length).IsEqualTo(RowCount - 1);
        await Assert.That(first[0][0]).IsEqualTo("north wind");
        stream.Position = 0;
        var last = await ExcelWorkbook.ReadAsync(stream, LastName).SingleAsync();
        await Assert.That(last[1]).IsEqualTo("inline");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Validates a later sheet relationship before exposing names or an earlier sheet row.</summary>
    /// <param name="target">Invalid final worksheet target.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("../outside.xml")]
    [Arguments("worksheets/missing.xml")]
    public async Task RejectsInvalidLaterTargetBeforeFirstRow(string target)
    {
        await using var stream = await WorkbookAsync(target);
        await Assert.That(async () => await ExcelWorkbook.ReadSheetNamesAsync(stream)).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        await using var rows = ExcelWorkbook.ReadAllAsync(stream).GetAsyncEnumerator();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Builds a ZIP with intentionally unordered relationships and worksheet entries.</summary>
    /// <param name="lastTarget">Target of the final sheet's relationship.</param>
    /// <returns>Rewound caller-owned workbook stream.</returns>
    private static async Task<MemoryStream> WorkbookAsync(string lastTarget)
    {
        var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, "xl/worksheets/z.xml", "<worksheet><sheetData><row>"
                + "<c r='B1' t='inlineStr'><is><t>inline</t></is></c><c r='C1'><v>7</v></c></row></sheetData></worksheet>");
            await PartAsync(archive, "xl/worksheets/e.xml", "<worksheet><sheetData/></worksheet>");
            await PartAsync(archive, "xl/worksheets/a.xml", "<worksheet><sheetData><row>"
                + "<c r='A1' t='s'><v>0</v></c><c r='C1' t='b'><v>1</v></c></row><row/>"
                + "<row><c r='B3' t='s'><v>1</v></c></row></sheetData></worksheet>");
            await PartAsync(archive, "xl/sharedStrings.xml", "<sst><si><r><t>north</t></r><r><t xml:space='preserve'> wind</t></r></si><si><t>end</t></si></sst>");
            await PartAsync(archive, "xl/workbook.xml", "<workbook xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'><sheets>"
                + "<sheet name='Alpha' sheetId='3' r:id='r30'/><sheet name='Empty' sheetId='1' r:id='r5'/>"
                + "<sheet name='Omega' sheetId='2' r:id='r10'/></sheets></workbook>");
            const string type = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet";
            await PartAsync(archive, "xl/_rels/workbook.xml.rels", $"<Relationships><Relationship Id='r10' Type='{type}' Target='{lastTarget}'/>"
                + $"<Relationship Id='r5' Type='{type}' Target='worksheets/e.xml'/>"
                + $"<Relationship Id='r30' Type='{type}' Target='/xl/worksheets/a.xml'/></Relationships>");
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>Writes one independently authored XML part.</summary>
    /// <param name="archive">ZIP archive.</param>
    /// <param name="name">Part name.</param>
    /// <param name="xml">Part contents.</param>
    /// <returns>Test completion.</returns>
    private static async Task PartAsync(ZipArchive archive, string name, string xml)
    {
        await using var output = await archive.CreateEntry(name).OpenAsync(CancellationToken.None);
        await using var writer = new StreamWriter(output);
        await writer.WriteAsync(xml);
    }
}
