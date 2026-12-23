// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structured-table relationship identity, type and target-mode validation.</summary>
public sealed class ExcelTableLinkTests
{
    /// <summary>Transitional table relationship type.</summary>
    private const string TableType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/table";

    /// <summary>Strict table relationship type.</summary>
    private const string StrictType = "http://purl.oclc.org/ooxml/officeDocument/relationships/table";

    /// <summary>Valid relative table link.</summary>
    private const string ValidLink = $"<Relationship Id='r1' Type='{TableType}' Target='../tables/tab.xml'/>";

    /// <summary>Rejects missing or conflicting identities and invalid relationship attributes.</summary>
    /// <param name="relationships">Worksheet relationship entries.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments($"{ValidLink}{ValidLink}")]
    [Arguments($"<Relationship Type='{TableType}' Target='../tables/tab.xml'/>")]
    [Arguments($"<Relationship Id='other' Type='{TableType}' Target='../tables/tab.xml'/>")]
    [Arguments("<Relationship Id='r1' Type='wrong' Target='../tables/tab.xml'/>")]
    [Arguments("<Relationship Id='r1' Target='../tables/tab.xml'/>")]
    [Arguments($"<Relationship Id='r1' Type='{TableType}'/>")]
    [Arguments($"<Relationship Id='r1' Type='{TableType}' Target=''/>")]
    [Arguments($"<Relationship Id='r1' Type='{TableType}' Target='   '/>")]
    [Arguments($"<Relationship Id='r1' Type='{TableType}' Target='../tables/tab.xml' TargetMode='External'/>")]
    [Arguments($"<Relationship Id='r1' Type='{TableType}' Target='../tables/tab.xml' TargetMode='Unknown'/>")]
    public async Task InvalidWorksheetLinksAreRejected(string relationships)
    {
        await using var stream = ExcelTableFixture.Create(relationships: relationships);
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream)).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Accepts both supported relationship families, explicit Internal mode and absolute package targets.</summary>
    /// <param name="relationships">Supported relationship metadata.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ValidLink)]
    [Arguments($"<Relationship Id='r1' Type='{StrictType}' Target='../tables/tab.xml'/>")]
    [Arguments($"<Relationship Id='r1' Type='{TableType}' Target='../tables/tab.xml' TargetMode='Internal'/>")]
    [Arguments($"<Relationship Id='r1' Type='{StrictType}' Target='/xl/tables/tab.xml' TargetMode='Internal'/>")]
    public async Task SupportedWorksheetLinksResolveTable(string relationships)
    {
        await using var stream = ExcelTableFixture.Create(relationships: relationships);
        var tables = await ExcelWorkbook.ReadTablesAsync(stream);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(tables[0].Name).IsEqualTo("Sensors");
        await Assert.That(tables[0].SheetName).IsEqualTo("Data");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A worksheet declaring a table cannot omit its relationship package part.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingWorksheetRelationshipsAreRejected()
    {
        await using var stream = ExcelTableFixture.Package(
            ("xl/workbook.xml", "<workbook xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'>"
                + "<sheets><sheet name='Data' sheetId='1' r:id='sheet'/></sheets></workbook>"),
            ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='sheet' Target='worksheets/sheet1.xml'/></Relationships>"),
            ("xl/worksheets/sheet1.xml", "<worksheet><sheetData/><tableParts count='1'><tablePart id='r1'/></tableParts></worksheet>"));
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream)).Throws<InvalidDataException>();
    }
}
