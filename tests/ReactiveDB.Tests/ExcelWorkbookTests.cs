// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Exercises real ZIP workbook parts through the streaming reader.</summary>
public sealed class ExcelWorkbookTests
{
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
                await PartAsync(archive, "xl/workbook.xml", "<workbook xmlns:r='urn:relationships'><sheets><sheet name='Data' r:id='r1'/></sheets></workbook>");
                await PartAsync(archive, "xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='r1' Target='worksheets/sheet1.xml'/></Relationships>");
                await PartAsync(archive, "xl/sharedStrings.xml", "<sst><si><r><t>hel</t></r><r><t>lo</t></r></si></sst>");
                await PartAsync(archive, "xl/worksheets/sheet1.xml", "<worksheet><sheetData><row>"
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
    [Arguments("<c r='A0'><v>1</v></c>")]
    public async Task RejectsInvalidCells(string cell)
    {
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, "xl/workbook.xml", "<workbook xmlns:r='urn:r'><sheets><sheet name='Data' r:id='r1'/></sheets></workbook>");
            await PartAsync(archive, "xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='r1' Target='worksheets/sheet1.xml'/></Relationships>");
            await PartAsync(archive, "xl/worksheets/sheet1.xml", $"<worksheet><sheetData><row>{cell}</row></sheetData></worksheet>");
        }

        stream.Position = 0;
        await Assert.That(async () => await ExcelWorkbook.ReadAsync(stream).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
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
