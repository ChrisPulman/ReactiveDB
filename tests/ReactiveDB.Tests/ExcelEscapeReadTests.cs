// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Exercises OOXML text escapes using independently authored workbook parts.</summary>
public sealed class ExcelEscapeReadTests
{
    /// <summary>Decodes shared and inline strings once while preserving malformed escape text.</summary>
    /// <param name="encoded">Text stored in the workbook XML.</param>
    /// <param name="expected">Decoded cell text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("_x0041_", "A")]
    [Arguments("_x0041__x0041__x0042_", "AAB")]
    [Arguments("before_x000A_after", "before\nafter")]
    [Arguments("_x005F_x0041_", "_x0041_")]
    [Arguments("_x005F_x005F_x0041_", "_x005FA")]
    [Arguments("_x005F_x005F_x005F_x0041_", "_x005F_x0041_")]
    [Arguments("_x00G1_", "_x00G1_")]
    [Arguments("_x004_", "_x004_")]
    [Arguments("_x00411_", "_x00411_")]
    [Arguments("_x0041", "_x0041")]
    [Arguments("_x00G1__x0041_", "_x00G1_A")]
    public async Task ReadsEscapedText(string encoded, string expected)
    {
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            await PartAsync(archive, "xl/workbook.xml", "<workbook xmlns:r='urn:relationships'><sheets><sheet name='Data' r:id='r1'/></sheets></workbook>");
            await PartAsync(archive, "xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='r1' Target='worksheets/sheet1.xml'/></Relationships>");
            await PartAsync(archive, "xl/sharedStrings.xml", $"<sst><si><t>{encoded}</t></si></sst>");
            await PartAsync(archive, "xl/worksheets/sheet1.xml", "<worksheet><sheetData><row>"
                + "<c r='A1' t='s'><v>0</v></c>"
                + $"<c r='B1' t='inlineStr'><is><t>{encoded}</t></is></c>"
                + "</row></sheetData></worksheet>");
        }

        stream.Position = 0;
        var row = await ExcelWorkbook.ReadAsync(stream, "Data").SingleAsync();
        await Assert.That(row[0]).IsEqualTo(expected);
        await Assert.That(row[1]).IsEqualTo(expected);
    }

    /// <summary>Writes an independently authored XML package part.</summary>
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
