// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks namespace boundaries and package-root worksheet locations.</summary>
public sealed class ExcelTableNamespaceTests
{
    /// <summary>Table relationship type.</summary>
    private const string TableType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/table";

    /// <summary>Verifies strict identifiers, sparse cells and worksheet-relative paths at the package root.</summary>
    /// <param name="filename">Package-relative table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("table.xml")]
    [Arguments("données!2026.xml")]
    public async Task RootWorksheet(string filename)
    {
        const decimal reading = 42M;
        const string worksheet = """
            <worksheet xmlns:x="urn:other" xmlns:r="http://purl.oclc.org/ooxml/officeDocument/relationships">
              <x:sheetData><row r="1"><c r="A1"><v>11</v></c></row></x:sheetData>
              <sheetData>
                <x:row r="1"><c r="A1"><v>22</v></c></x:row>
                <row r="1"><x:c r="A1"><v>33</v></x:c><c r="A1"><v>42</v></c></row>
              </sheetData>
              <tableParts><tablePart r:id="one"/></tableParts>
            </worksheet>
            """;
        await using var source = ExcelTableFixture.Package(
            ("xl/workbook.xml", "<workbook><sheets><sheet name='Data' id='sheet'/></sheets></workbook>"),
            ("xl/_rels/workbook.xml.rels", "<Relationships><Relationship Id='sheet' Target='/data.xml'/></Relationships>"),
            ("data.xml", worksheet),
            ("_rels/data.xml.rels", $"<Relationships><Relationship Id='one' Type='{TableType}' Target='{filename}'/></Relationships>"),
            (filename, "<table displayName='One' ref='A1' headerRowCount='0'><tableColumns><tableColumn name='Reading'/></tableColumns></table>"));
        var row = await ExcelWorkbook.ReadTableAsync(source, "One").SingleAsync();
        await Assert.That(row[0]).IsEqualTo((object)reading);
    }

    /// <summary>Rejects relationship lookalikes and invalid paths even when an entry exists.</summary>
    /// <param name="target">Worksheet target.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("worksheets//sheet.xml")]
    [Arguments("worksheets/./sheet.xml")]
    [Arguments("worksheets/sh%65et.xml")]
    public async Task RejectsMalformedSheetPath(string target)
    {
        await using var source = ExcelTableFixture.Package(
            ("xl/workbook.xml", "<workbook><sheets><sheet name='Data' id='sheet'/></sheets></workbook>"),
            ("xl/_rels/workbook.xml.rels", $"<Relationships><Relationship Id='sheet' Target='{target}'/></Relationships>"),
            ($"xl/{target}", "<worksheet><tableParts><tablePart id='one'/></tableParts></worksheet>"));
        await Assert.That(() => ExcelWorkbook.ReadTablesAsync(source)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects identifiers outside the document relationship namespaces.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsForeignIdentifier()
    {
        await using var source = ExcelTableFixture.Create(parts: "<tableParts><tablePart xmlns:x='urn:unknown' x:id='r1'/></tableParts>");
        await Assert.That(() => ExcelWorkbook.ReadTablesAsync(source)).Throws<InvalidDataException>();
    }

    /// <summary>Ignores nested and foreign relationship entries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoresRelationshipDecoys()
    {
        const string decoys = "<x:Relationship xmlns:x='urn:other' Id='r1'/><wrapper><Relationship Id='r1'/></wrapper>";
        await using var source = ExcelTableFixture.Create(relationships: $"{decoys}<Relationship Id='r1' Type='{TableType}' Target='../tables/tab.xml'/>");
        var tables = await ExcelWorkbook.ReadTablesAsync(source);
        await Assert.That(tables.Count).IsEqualTo(1);
    }

    /// <summary>Skips foreign scalar values and nested decoys while reading cached formula results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CachedValues()
    {
        const string rows = """
            <row r="3" xmlns:x="urn:foreign">
              <c r="B3"><f>1+1</f><x:v>99</x:v><v>2</v></c>
              <c r="C3"><ext><v>33</v></ext></c>
            </row>
            <row r="4"><c r="B4"/><c r="C4" t="str"><v>reading</v></c></row>
            """;
        const decimal expected = 2M;
        await using var source = ExcelTableFixture.Create(rows: rows);
        var result = await ExcelWorkbook.ReadTableTypedAsync(source, "Sensors").ToArrayAsync();
        await Assert.That(result[0][0]).IsEqualTo((object)expected);
        await Assert.That(result[0][1]).IsNull();
        await Assert.That(result[1][0]).IsNull();
        await Assert.That(result[1][1]).IsEqualTo((object)"reading");
    }
}
