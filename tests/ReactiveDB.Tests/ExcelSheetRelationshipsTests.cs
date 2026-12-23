// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks independent malformed workbook relationship metadata before streaming rows.</summary>
public sealed class ExcelSheetRelationshipsTests
{
    /// <summary>Worksheet relationship type.</summary>
    private const string WorksheetType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet";

    /// <summary>Valid second relationship.</summary>
    private const string ValidSecond = $"<Relationship Id='rId2' Type='{WorksheetType}' Target='worksheets/two.xml'/>";

    /// <summary>Second worksheet reference.</summary>
    private const string SecondId = "rId2";

    /// <summary>Rejects malformed relationships during discovery and before the first valid sheet row.</summary>
    /// <param name="relationship">Second relationship metadata.</param>
    /// <param name="reference">Second sheet relationship reference.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments($"{ValidSecond}{ValidSecond}", SecondId)]
    [Arguments($"<Relationship Type='{WorksheetType}' Target='worksheets/two.xml'/>", SecondId)]
    [Arguments(ValidSecond, "unknown")]
    [Arguments("<Relationship Id='rId2' Target='worksheets/one.xml'/>", SecondId)]
    [Arguments("<Relationship Id='rId2' Target='//host/share'/>", SecondId)]
    [Arguments("<Relationship Id='rId2' Target='worksheets/two.xml#fragment'/>", SecondId)]
    [Arguments("<Relationship Id='rId2' Target='worksheets/two.xml?x'/>", SecondId)]
    [Arguments("<Relationship Id='rId2' Type='wrong' Target='worksheets/two.xml'/>", SecondId)]
    [Arguments($"<Relationship Id='rId2' Type='{WorksheetType}' Target='../outside.xml'/>", SecondId)]
    [Arguments($"<Relationship Id='rId2' Type='{WorksheetType}' Target='https://example.test/sheet.xml' TargetMode='External'/>", SecondId)]
    [Arguments($"<Relationship Id='rId2' Type='{WorksheetType}' Target='worksheets/missing.xml'/>", SecondId)]
    [Arguments($"<Relationship Id='rId2' Type='{WorksheetType}'/>", SecondId)]
    public async Task RejectsInvalidRelationshipsBeforeRows(string relationship, string reference)
    {
        await using var package = Fixture(relationship, reference);
        await Assert.That(async () => await ExcelWorkbook.ReadSheetNamesAsync(package, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(package.CanRead).IsTrue();
        package.Position = 0;
        await using var rows = ExcelWorkbook.ReadAllAsync(package, CancellationToken.None).GetAsyncEnumerator();
        await Assert.That(async () => await rows.MoveNextAsync()).Throws<InvalidDataException>();
        await Assert.That(package.CanRead).IsTrue();
    }

    /// <summary>Constructs an independent two-sheet ZIP package with one valid first sheet.</summary>
    /// <param name="relationship">Additional relationship XML.</param>
    /// <param name="reference">Second worksheet reference.</param>
    /// <returns>Package positioned at its start.</returns>
    private static MemoryStream Fixture(string relationship, string reference)
    {
        var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            const string workbookNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            const string relationshipNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            Add(zip, "xl/workbook.xml", $"<workbook xmlns='{workbookNamespace}' xmlns:r='{relationshipNamespace}'><sheets>"
                + $"<sheet name='First' sheetId='1' r:id='rId1'/><sheet name='Second' sheetId='2' r:id='{reference}'/></sheets></workbook>");
            Add(zip, "xl/_rels/workbook.xml.rels", "<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>"
                + $"<Relationship Id='rId1' Type='{WorksheetType}' Target='worksheets/one.xml'/>{relationship}</Relationships>");
            const string sheet = $"<worksheet xmlns='{workbookNamespace}'><sheetData><row r='1'><c r='A1'><v>1</v></c></row></sheetData></worksheet>";
            Add(zip, "xl/worksheets/one.xml", sheet);
            Add(zip, "xl/worksheets/two.xml", sheet);
        }

        output.Position = 0;
        return output;
    }

    /// <summary>Writes one literal XML fixture entry.</summary>
    /// <param name="zip">Package.</param>
    /// <param name="name">Entry path.</param>
    /// <param name="xml">Literal XML.</param>
    private static void Add(ZipArchive zip, string name, string xml)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(xml);
    }
}
