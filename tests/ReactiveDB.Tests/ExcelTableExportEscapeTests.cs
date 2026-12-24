// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks structured table header escaping in both package metadata and worksheet cells.</summary>
public sealed class ExcelTableExportEscapeTests
{
    /// <summary>Worksheet name.</summary>
    private const string SheetName = "Data";

    /// <summary>Table display name.</summary>
    private const string TableName = "Sensors";

    /// <summary>One header and one data row.</summary>
    private const int WorksheetRows = 2;

    /// <summary>Escaped wire spelling of a literal spreadsheet escape.</summary>
    private const string EncodedLiteral = "_x005F_x0041_";

    /// <summary>Distinct literal escapes, XML punctuation and significant whitespace.</summary>
    private static readonly string[] Headers =
    [
        "_x0041_",
        "_x005F_x0041_",
        "A & B < C > \"quote\" 'apostrophe'",
        "  edges  ",
        "line\tbreak\nand\rcarriage",
    ];

    /// <summary>Escaped headers survive discovery, raw worksheet reads and table reads for both writers.</summary>
    /// <param name="typed">Whether to use the typed sheet writer.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task HeaderEscapingRoundTrips(bool typed)
    {
        object?[][] data = [["one", "two", "three", "four", "five"]];
        ExcelWorksheet[] sheets = [new(SheetName, data.ToAsyncEnumerable()) { Table = new(TableName, Headers) }];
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
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(tables[0].Name).IsEqualTo(TableName);
        await Assert.That(tables[0].Columns).IsEquivalentTo(Headers, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadAsync(stream, SheetName, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(WorksheetRows);
        await Assert.That(rows[0].Length).IsEqualTo(Headers.Length);
        await Assert.That(rows[1].Length).IsEqualTo(Headers.Length);
        for (var index = 0; index < Headers.Length; index++)
        {
            await Assert.That(rows[0][index]).IsEqualTo(Headers[index]);
            await Assert.That(rows[1][index]).IsEqualTo(data[0][index]);
        }

        stream.Position = 0;
        var tableRows = await ExcelWorkbook.ReadTableAsync(stream, TableName, CancellationToken.None).ToArrayAsync();
        await Assert.That(tableRows.Length).IsEqualTo(1);
        await Assert.That(tableRows[0].Length).IsEqualTo(Headers.Length);
        for (var index = 0; index < Headers.Length; index++)
        {
            await Assert.That(tableRows[0][index]).IsEqualTo(data[0][index]);
        }

        await CheckPartsAsync(stream);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks that literal spreadsheet escapes are protected in each written package part.</summary>
    /// <param name="stream">Completed workbook.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckPartsAsync(Stream stream)
    {
        stream.Position = 0;
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var table = await ReadPartAsync(archive, "xl/tables/table1.xml");
        var sheet = await ReadPartAsync(archive, "xl/worksheets/sheet1.xml");
        await Assert.That(table.Contains(EncodedLiteral, StringComparison.Ordinal)).IsTrue();
        await Assert.That(sheet.Contains(EncodedLiteral, StringComparison.Ordinal)).IsTrue();
        await Assert.That(table.Contains("&amp;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(sheet.Contains("&amp;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Reads one required package entry.</summary>
    /// <param name="archive">Workbook archive.</param>
    /// <param name="name">Package path.</param>
    /// <returns>Entry XML text.</returns>
    /// <exception cref="InvalidDataException">The entry is missing.</exception>
    private static async Task<string> ReadPartAsync(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name) ?? throw new InvalidDataException("Expected workbook part is missing.");
        await using var input = await entry.OpenAsync(CancellationToken.None);
        using var reader = new StreamReader(input);
        return await reader.ReadToEndAsync(CancellationToken.None);
    }
}
