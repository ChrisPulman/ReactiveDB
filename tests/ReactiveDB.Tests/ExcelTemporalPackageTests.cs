// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB.Tests;

/// <summary>Independently inspects the package metadata and cell style indexes of typed Excel exports.</summary>
public sealed class ExcelTemporalPackageTests
{
    /// <summary>Spreadsheet XML namespace.</summary>
    private static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>Checks content type, relationship, format definitions and numeric cell styles.</summary>
    /// <param name="multiple">Whether to export two worksheets.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TypedExportsDeclareStylesAndUseTheirIndexes(bool multiple)
    {
        const int year = 1900;
        const int noon = 12;
        const int morning = 6;
        const int expectedStyles = 5;
        object?[][] rows =
        [
            [1M, new DateOnly(year, 1, 1), new TimeOnly(noon, 0), new DateTime(year, 1, 1, morning, 0, 0, DateTimeKind.Unspecified), TimeSpan.FromHours(noon)],
        ];
        await using var stream = new MemoryStream();
        if (multiple)
        {
            ExcelWorksheet[] sheets = [new("First", rows.ToAsyncEnumerable()), new("Second", rows.ToAsyncEnumerable())];
            await ExcelWorkbook.WriteSheetsTypedAsync(stream, sheets, CancellationToken.None);
        }
        else
        {
            await ExcelWorkbook.WriteTypedAsync(stream, rows.ToAsyncEnumerable(), "First", CancellationToken.None);
        }

        stream.Position = 0;
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var types = Read(archive, "[Content_Types].xml");
        XNamespace contentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
        var matchingTypes = Find(types.Elements(contentTypes + "Override"), "PartName", "/xl/styles.xml");
        await Assert.That(matchingTypes.Count).IsEqualTo(1);
        var styleType = matchingTypes[0];
        await Assert.That((string?)styleType.Attribute("ContentType")).IsEqualTo("application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
        var relationships = Read(archive, "xl/_rels/workbook.xml.rels");
        XNamespace package = "http://schemas.openxmlformats.org/package/2006/relationships";
        var matchingRelationships = Find(
            relationships.Elements(package + "Relationship"),
            nameof(Type),
            "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles");
        await Assert.That(matchingRelationships.Count).IsEqualTo(1);
        var styleRelationship = matchingRelationships[0];
        await Assert.That((string?)styleRelationship.Attribute("Target")).IsEqualTo("styles.xml");
        var styles = Read(archive, "xl/styles.xml").Element(Spreadsheet + "cellXfs")!;
        await Assert.That((int?)styles.Attribute("count")).IsEqualTo(expectedStyles);
        var formats = new List<string?>();
        foreach (var format in styles.Elements(Spreadsheet + "xf"))
        {
            formats.Add((string?)format.Attribute("numFmtId"));
        }

        await Assert.That(string.Join(",", formats)).IsEqualTo("0,14,21,22,46");
        await CheckCellsAsync(Read(archive, "xl/worksheets/sheet1.xml"));
        if (multiple)
        {
            await CheckCellsAsync(Read(archive, "xl/worksheets/sheet2.xml"));
        }
    }

    /// <summary>Checks that temporal cells are numeric serials referencing the exported style table.</summary>
    /// <param name="worksheet">Exported worksheet XML.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckCellsAsync(XElement worksheet)
    {
        const int expectedCells = 5;
        var cells = new List<XElement>();
        var values = new List<string?>();
        foreach (var cell in worksheet.Descendants(Spreadsheet + "c"))
        {
            cells.Add(cell);
            values.Add((string?)cell.Element(Spreadsheet + "v"));
        }

        await Assert.That(cells.Count).IsEqualTo(expectedCells);
        await Assert.That(string.Join(",", values)).IsEqualTo("1,1,0.5,1.25,0.5");
        for (var index = 1; index < cells.Count; index++)
        {
            await Assert.That((int?)cells[index].Attribute("s")).IsEqualTo(index);
            await Assert.That(cells[index].Attribute("t")?.Value is null or "n").IsTrue();
        }
    }

    /// <summary>Collects package elements matching an exact attribute value.</summary>
    /// <param name="elements">Elements in package order.</param>
    /// <param name="attribute">Attribute name.</param>
    /// <param name="value">Required value.</param>
    /// <returns>All matching elements.</returns>
    private static List<XElement> Find(IEnumerable<XElement> elements, string attribute, string value)
    {
        var result = new List<XElement>();
        foreach (var element in elements)
        {
            if ((string?)element.Attribute(attribute) == value)
            {
                result.Add(element);
            }
        }

        return result;
    }

    /// <summary>Loads one package XML part without using the Excel reader.</summary>
    /// <param name="archive">Exported package.</param>
    /// <param name="name">Part path.</param>
    /// <returns>The XML root.</returns>
    private static XElement Read(ZipArchive archive, string name)
    {
        using var input = archive.GetEntry(name)!.Open();
        return XElement.Load(input);
    }
}
