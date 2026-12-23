// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structured table discovery across workbook sheets and package relationships.</summary>
public sealed class ExcelTableWorkbookTests
{
    /// <summary>Spreadsheet namespace.</summary>
    private const string Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>Office relationship namespace.</summary>
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Package relationship namespace.</summary>
    private const string Relationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Preserves physical sheet and tableParts order rather than relationship declaration order.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MultipleSheetsAndReorderedTables()
    {
        await using var stream = Package(0);
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        const int count = 3;
        const int last = 2;
        await Assert.That(tables.Count).IsEqualTo(count);
        await Assert.That(tables[0].Name).IsEqualTo("Second");
        await Assert.That(tables[1].Name).IsEqualTo("First");
        await Assert.That(tables[last].Name).IsEqualTo("Third");
        await Assert.That(tables[0].SheetName).IsEqualTo("Alpha");
        await Assert.That(tables[last].SheetName).IsEqualTo("Beta");
    }

    /// <summary>Rejects global duplicate names, reused targets and missing relationship or table parts.</summary>
    /// <param name="scenario">Invalid package variant.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task InvalidWorkbookTablesAreRejected(int scenario)
    {
        await using var stream = Package(scenario);
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a namespace-qualified workbook with independent table parts.</summary>
    /// <param name="scenario">Zero for valid metadata or a selected corruption.</param>
    /// <returns>Seekable workbook package.</returns>
    private static MemoryStream Package(int scenario)
    {
        const int repeatedTarget = 2;
        const int missingRelationships = 3;
        const int missingTable = 4;
        var entries = new List<(string Path, string Xml)>
        {
            ("xl/workbook.xml", $"""
                <workbook xmlns="{Spreadsheet}" xmlns:r="{Office}">
                  <sheets><sheet name="Alpha" sheetId="1" r:id="a"/><sheet name="Beta" sheetId="2" r:id="b"/></sheets>
                </workbook>
                """),
            ("xl/_rels/workbook.xml.rels", $"""
                <Relationships xmlns="{Relationships}">
                  <Relationship Id="b" Target="worksheets/b.xml"/><Relationship Id="a" Target="worksheets/a.xml"/>
                </Relationships>
                """),
            ("xl/worksheets/a.xml", $"""
                <worksheet xmlns="{Spreadsheet}" xmlns:r="{Office}">
                  <sheetData/><tableParts count="2"><tablePart r:id="two"/><tablePart r:id="one"/></tableParts>
                </worksheet>
                """),
            ("xl/worksheets/b.xml", $"<worksheet xmlns=\"{Spreadsheet}\" xmlns:r=\"{Office}\"><sheetData/><tableParts count=\"1\"><tablePart r:id=\"three\"/></tableParts></worksheet>"),
            ("xl/worksheets/_rels/b.xml.rels", Rel("three", "third.xml")),
            ("xl/tables/first.xml", Table("First")),
            ("xl/tables/third.xml", Table(scenario == 1 ? "FIRST" : "Third")),
        };
        if (scenario != missingRelationships)
        {
            var target = scenario == repeatedTarget ? "first.xml" : "second.xml";
            var xml = $"<Relationships xmlns=\"{Relationships}\">{Link("one", "first.xml")}{Link("two", target)}</Relationships>";
            entries.Add(("xl/worksheets/_rels/a.xml.rels", xml));
        }

        if (scenario != missingTable)
        {
            entries.Add(("xl/tables/second.xml", Table("Second")));
        }

        return ExcelTableFixture.Package(entries.ToArray());
    }

    /// <summary>Creates a package relationship document.</summary>
    /// <param name="id">Relationship identifier.</param>
    /// <param name="target">Table filename.</param>
    /// <returns>Relationship XML.</returns>
    private static string Rel(string id, string target) => $"<Relationships xmlns=\"{Relationships}\">{Link(id, target)}</Relationships>";

    /// <summary>Creates one correctly typed table relationship.</summary>
    /// <param name="id">Relationship identifier.</param>
    /// <param name="target">Table filename.</param>
    /// <returns>Relationship XML element.</returns>
    private static string Link(string id, string target) => $"<Relationship Id=\"{id}\" Type=\"{Office}/table\" Target=\"../tables/{target}\"/>";

    /// <summary>Creates one namespace-qualified single-column table.</summary>
    /// <param name="name">Display name.</param>
    /// <returns>Table XML.</returns>
    private static string Table(string name) => $"<table xmlns=\"{Spreadsheet}\" displayName=\"{name}\" ref=\"A1:A2\"><tableColumns count=\"1\"><tableColumn name=\"Value\"/></tableColumns></table>";
}
