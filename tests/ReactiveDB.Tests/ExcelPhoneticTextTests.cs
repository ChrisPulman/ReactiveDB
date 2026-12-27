// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks worksheet text that carries a phonetic guide.</summary>
public sealed class ExcelPhoneticTextTests
{
    /// <summary>Cell text without the phonetic guides.</summary>
    private static readonly object?[] VisibleText = ["Tokyo", "Kyoto"];

    /// <summary>Returns the visible text without the reading in shared and inline strings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PhoneticGuidesAreNotCellText()
    {
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            await WriteAsync(archive, "xl/workbook.xml", """<workbook xmlns:r="r"><sheets><sheet name="A" r:id="rId1"/></sheets></workbook>""");
            await WriteAsync(archive, "xl/_rels/workbook.xml.rels", """<Relationships><Relationship Id="rId1" Target="worksheets/sheet1.xml"/></Relationships>""");
            await WriteAsync(archive, "xl/sharedStrings.xml", """<sst><si><r><t>To</t></r><r><t>kyo</t></r><rPh sb="0" eb="2"><t>reading</t></rPh></si></sst>""");
            await WriteAsync(
                archive,
                "xl/worksheets/sheet1.xml",
                """<worksheet><sheetData><row><c t="s"><v>0</v></c><c t="inlineStr"><is><t>Kyoto</t><rPh sb="0" eb="1"><t>reading</t></rPh></is></c></row></sheetData></worksheet>""");
        }

        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadTypedAsync(stream).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]).IsEquivalentTo(VisibleText);
    }

    /// <summary>Writes one package part.</summary>
    /// <param name="archive">Package.</param>
    /// <param name="name">Part name.</param>
    /// <param name="xml">Content.</param>
    /// <returns>Completion.</returns>
    private static async Task WriteAsync(ZipArchive archive, string name, string xml)
    {
        await using var output = await archive.CreateEntry(name).OpenAsync();
        await using var writer = new StreamWriter(output);
        await writer.WriteAsync(xml);
    }
}
