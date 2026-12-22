// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Exercises real ZIP workbook parts through the streaming reader.</summary>
public sealed class ExcelWorkbookTests
{
    /// <summary>Workbook package part.</summary>
    private const string WorkbookPart = "xl/workbook.xml";

    /// <summary>Workbook relationships package part.</summary>
    private const string RelationshipsPart = "xl/_rels/workbook.xml.rels";

    /// <summary>Worksheet package part.</summary>
    private const string WorksheetPart = "xl/worksheets/sheet1.xml";

    /// <summary>Preserves sparse cells, strings and cached formula values in a real file.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsWorkbookFile()
    {
        const int expectedRows = 3;
        const decimal cachedValue = 3M;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            await using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
            {
                await PartAsync(archive, WorkbookPart, "<workbook xmlns:r='urn:relationships'><sheets><sheet name='Data' r:id='r1'/></sheets></workbook>");
                await PartAsync(archive, RelationshipsPart, "<Relationships><Relationship Id='r1' Target='worksheets/sheet1.xml'/></Relationships>");
                await PartAsync(archive, "xl/sharedStrings.xml", "<sst><si><r><t>hel</t></r><r><t>lo</t></r></si></sst>");
                await PartAsync(archive, WorksheetPart, "<worksheet><sheetData><row>"
                    + "<c r='A1' t='s'><v>0</v></c><c r='C1' t='b'><v>1</v></c><c r='D1'><f>1+2</f><v>3</v></c></row>"
                    + "<row/><row><c r='B3' t='inlineStr'><is><t></t></is></c></row></sheetData></worksheet>");
            }

            file.Position = 0;
            var rows = await ExcelWorkbook.ReadAsync(file, "Data").ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(expectedRows);
            await Assert.That(rows[0][0]).IsEqualTo("hello");
            await Assert.That(rows[0][1]).IsNull();
            await Assert.That((bool)rows[0][2]!).IsTrue();
            await Assert.That(rows[0][3]).IsEqualTo(cachedValue);
            await Assert.That(rows[1].Length).IsEqualTo(0);
            await Assert.That(rows[2][1]).IsEqualTo(string.Empty);
            await Assert.That(file.CanRead).IsTrue();
            using var execution = new CancellationTokenSource();
            using var enumeration = new CancellationTokenSource();
            file.Position = 0;
            var linkedRowCount = 0;
            await foreach (var row in ExcelWorkbook.ReadAsync(file, "Data", execution.Token).WithCancellation(enumeration.Token))
            {
                await Assert.That(row).IsNotNull();
                linkedRowCount++;
            }

            await Assert.That(linkedRowCount).IsEqualTo(expectedRows);
            file.Position = 0;
            await Assert.That(async () => await ExcelWorkbook.ReadAsync(file, "Missing").ToArrayAsync()).Throws<InvalidDataException>();
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Rejects cancellation before reading or allocating a package.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ObservesCancellation()
    {
        await using var stream = new MemoryStream();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(async () => await ExcelWorkbook.ReadAsync(stream, cancellationToken: source.Token).ToArrayAsync()).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects malformed cell values while preserving caller stream ownership.</summary>
    /// <param name="cell">Malformed worksheet cell.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("<c r='A1' t='b'><v>2</v></c>")]
    [Arguments("<c r='A1' t='s'><v>4</v></c>")]
    [Arguments("<c><v>1E9999</v></c>")]
    [Arguments("<c r='A0'><v>1</v></c>")]
    public async Task RejectsInvalidCells(string cell)
    {
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, WorkbookPart, "<workbook xmlns:r='urn:r'><sheets><sheet name='Data' r:id='r1'/></sheets></workbook>");
            await PartAsync(archive, RelationshipsPart, "<Relationships><Relationship Id='r1' Target='worksheets/sheet1.xml'/></Relationships>");
            await PartAsync(archive, WorksheetPart, $"<worksheet><sheetData><row>{cell}</row></sheetData></worksheet>");
        }

        stream.Position = 0;
        await Assert.That(async () => await ExcelWorkbook.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects unsafe worksheet relationships and missing package parts.</summary>
    /// <param name="relationship">Relationship XML.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("<Relationship Id='r1' TargetMode='External' Target='https://example.invalid'/>")]
    [Arguments("<Relationship Id='r1' Target='../outside.xml'/>")]
    [Arguments("<Relationship Id='r1' Target='c:outside.xml'/>")]
    [Arguments("<Relationship Id='r1' Target='a\\outside.xml'/>")]
    [Arguments("<Relationship Id='r1'/>")]
    [Arguments("<Relationship Id='other' Target='worksheets/sheet1.xml'/>")]
    public async Task RejectsUnsafeRelationships(string relationship)
    {
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, WorkbookPart, "<workbook xmlns:r='urn:r'><sheet name='Data' r:id='r1'/></workbook>");
            await PartAsync(archive, RelationshipsPart, $"<Relationships>{relationship}</Relationships>");
        }

        stream.Position = 0;
        await Assert.That(async () => await ExcelWorkbook.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects duplicate package names before reading metadata.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsDuplicateParts()
    {
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, WorkbookPart, "<workbook/>");
            await PartAsync(archive, WorkbookPart, "<workbook/>");
        }

        stream.Position = 0;
        await Assert.That(async () => await ExcelWorkbook.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Rejects descending or out-of-range sparse cell references.</summary>
    /// <param name="cells">Invalid row content.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("<c r='B1'/><c r='A1'/>")]
    [Arguments("<c r='XFE1'/>")]
    [Arguments("<c t='s'><v>invalid</v></c>")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsCellLayout(string cells) => RejectsInvalidCells(cells);

    /// <summary>Reads cached text, errors, dates and missing values with implicit cell positions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ReadsImplicitCellsAndAbsoluteTargets()
    {
        const int expectedCells = 5;
        const int dateCell = 2;
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, WorkbookPart, "<workbook><sheet name='Data'/></workbook>");
            await PartAsync(archive, RelationshipsPart, "<Relationships><Relationship Target='/xl/worksheets/sheet1.xml'/></Relationships>");
            await PartAsync(archive, WorksheetPart, "<worksheet><row>"
                + "<c t='str'><v>text</v></c><c t='e'><v>#N/A</v></c><c t='d'><v>2024-01-01</v></c>"
                + "<c t='b'><v>0</v></c><c/></row></worksheet>");
        }

        stream.Position = 0;
        var row = await ExcelWorkbook.ReadAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row.Length).IsEqualTo(expectedCells);
        await Assert.That(row[0]).IsEqualTo("text");
        await Assert.That(row[1]).IsEqualTo("#N/A");
        await Assert.That(row[dateCell]).IsEqualTo("2024-01-01");
        const int booleanFromEnd = 2;
        await Assert.That((bool)row[^booleanFromEnd]!).IsFalse();
        await Assert.That(row[^1]).IsNull();
    }

    /// <summary>Rejects excessive part counts before metadata parsing.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsExcessivePartCount()
    {
        const int excessiveEntries = 4_097;
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var index = 0; index < excessiveEntries; index++)
            {
                _ = archive.CreateEntry($"part{index}");
            }
        }

        stream.Position = 0;
        await Assert.That(async () => await ExcelWorkbook.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Writes a real XML ZIP part.</summary>
    /// <param name="archive">Fixture archive.</param>
    /// <param name="name">Part name.</param>
    /// <param name="xml">XML content.</param>
    /// <returns>Completion.</returns>
    private static async Task PartAsync(ZipArchive archive, string name, string xml)
    {
        await using var stream = await archive.CreateEntry(name).OpenAsync(CancellationToken.None);
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(xml);
    }
}
