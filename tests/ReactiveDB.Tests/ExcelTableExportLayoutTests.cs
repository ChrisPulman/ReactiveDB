// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB.Tests;

/// <summary>Checks exported table package layout independently of the workbook reader.</summary>
public sealed class ExcelTableExportLayoutTests
{
    /// <summary>Table content type.</summary>
    private const string TableContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.table+xml";

    /// <summary>Table relationship identifier on its worksheet.</summary>
    private const string TableRelationship = "rId1";

    /// <summary>Measurement column name.</summary>
    private const string ValueColumn = "Value";

    /// <summary>Second identifier in the fixture.</summary>
    private const int SecondId = 2;

    /// <summary>First sample measurement.</summary>
    private const int FirstValue = 10;

    /// <summary>Second sample measurement.</summary>
    private const int SecondValue = 20;

    /// <summary>Spreadsheet namespace.</summary>
    private static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>Package relationships namespace.</summary>
    private static readonly XNamespace PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Document relationships namespace.</summary>
    private static readonly XNamespace DocumentRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Package content type namespace.</summary>
    private static readonly XNamespace ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";

    /// <summary>Writes mixed plain and table sheets with coherent table references.</summary>
    /// <param name="typed">Whether to use the typed export method.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritesTablePartsForTheirSheetOrdinals(bool typed)
    {
        object?[][] plain = [["plain"]];
        object?[][] rows = [[1, FirstValue], [SecondId, SecondValue]];
        ExcelWorksheet[] sheets =
        [
            new("Plain", plain.ToAsyncEnumerable()),
            new("Data", rows.ToAsyncEnumerable()) { Table = new("Sensors", ["Id", ValueColumn]) },
            new("Empty", AsyncEnumerable.Empty<object?[]>()) { Table = new("EmptyData", ["Id", ValueColumn]) },
        ];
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
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var plainSheet = ReadPart(archive, "xl/worksheets/sheet1.xml");
        await Assert.That(plainSheet.Root!.Element(Spreadsheet + "tableParts")).IsNull();
        await Assert.That(archive.GetEntry("xl/tables/table1.xml")).IsNull();
        await Assert.That(archive.GetEntry("xl/worksheets/_rels/sheet1.xml.rels")).IsNull();
        await CheckTableAsync(archive, "2", "Sensors", "A1:B3");
        await CheckTableAsync(archive, "3", "EmptyData", "A1:B1");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks the worksheet table reference, relationship and content-type override.</summary>
    /// <param name="archive">Workbook ZIP.</param>
    /// <param name="ordinal">One-based sheet ordinal.</param>
    /// <param name="name">Expected table name.</param>
    /// <param name="reference">Expected table range.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckTableAsync(ZipArchive archive, string ordinal, string name, string reference)
    {
        var worksheet = ReadPart(archive, $"xl/worksheets/sheet{ordinal}.xml");
        var parts = worksheet.Root!.Element(Spreadsheet + "tableParts");
        await Assert.That(parts).IsNotNull();
        await Assert.That((string?)parts!.Attribute("count")).IsEqualTo("1");
        var entries = new List<XElement>(parts.Elements(Spreadsheet + "tablePart"));
        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That((string?)entries[0].Attribute(DocumentRelationships + "id")).IsEqualTo(TableRelationship);

        var relationships = ReadPart(archive, $"xl/worksheets/_rels/sheet{ordinal}.xml.rels");
        var relations = new List<XElement>(relationships.Root!.Elements(PackageRelationships + "Relationship"));
        await Assert.That(relations.Count).IsEqualTo(1);
        var relation = relations[0];
        await Assert.That((string?)relation.Attribute("Id")).IsEqualTo(TableRelationship);
        await Assert.That((string?)relation.Attribute(nameof(Type))).IsEqualTo($"{DocumentRelationships.NamespaceName}/table");
        var target = (string?)relation.Attribute("Target");
        await Assert.That(target).IsNotNull();
        var baseUri = new Uri($"https://package.invalid/xl/worksheets/sheet{ordinal}.xml");
        var path = new Uri(baseUri, target!).AbsolutePath;
        await Assert.That(path).IsEqualTo($"/xl/tables/table{ordinal}.xml");
        await CheckContentTypeAsync(archive, path);
        await CheckDefinitionAsync(archive, path.TrimStart('/'), ordinal, name, reference);
    }

    /// <summary>Checks the exact table part content type declaration.</summary>
    /// <param name="archive">Workbook ZIP.</param>
    /// <param name="path">Absolute package part path.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckContentTypeAsync(ZipArchive archive, string path)
    {
        var found = 0;
        foreach (var item in ReadPart(archive, "[Content_Types].xml").Descendants(ContentTypes + "Override"))
        {
            if ((string?)item.Attribute("PartName") != path)
            {
                continue;
            }

            found++;
            await Assert.That((string?)item.Attribute("ContentType")).IsEqualTo(TableContentType);
        }

        await Assert.That(found).IsEqualTo(1);
    }

    /// <summary>Checks table definition fields and generated worksheet headers.</summary>
    /// <param name="archive">Workbook ZIP.</param>
    /// <param name="path">Table part path.</param>
    /// <param name="ordinal">One-based sheet ordinal.</param>
    /// <param name="name">Table display name.</param>
    /// <param name="reference">Table range.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckDefinitionAsync(ZipArchive archive, string path, string ordinal, string name, string reference)
    {
        var table = ReadPart(archive, path).Root!;
        await Assert.That(table.Name).IsEqualTo(Spreadsheet + "table");
        await Assert.That((string?)table.Attribute("id")).IsEqualTo(ordinal);
        await Assert.That((string?)table.Attribute(nameof(name))).IsEqualTo(name);
        await Assert.That((string?)table.Attribute("displayName")).IsEqualTo(name);
        await Assert.That((string?)table.Attribute("ref")).IsEqualTo(reference);
        await Assert.That((string?)table.Element(Spreadsheet + "autoFilter")?.Attribute("ref")).IsEqualTo(reference);
        await Assert.That((string?)table.Element(Spreadsheet + "tableStyleInfo")?.Attribute(nameof(name))).IsEqualTo("TableStyleMedium2");
        var columns = table.Element(Spreadsheet + "tableColumns");
        await Assert.That((string?)columns?.Attribute("count")).IsEqualTo("2");
        var entries = new List<XElement>(columns!.Elements(Spreadsheet + "tableColumn"));
        const int columnCount = 2;
        await Assert.That(entries.Count).IsEqualTo(columnCount);
        await Assert.That((string?)entries[0].Attribute(nameof(name))).IsEqualTo("Id");
        await Assert.That((string?)entries[1].Attribute(nameof(name))).IsEqualTo(ValueColumn);
        var sheet = ReadPart(archive, $"xl/worksheets/sheet{ordinal}.xml");
        var cells = new List<XElement>(sheet.Descendants(Spreadsheet + "c"));
        await Assert.That(cells[0].Element(Spreadsheet + "is")?.Element(Spreadsheet + "t")?.Value).IsEqualTo("Id");
        await Assert.That(cells[1].Element(Spreadsheet + "is")?.Element(Spreadsheet + "t")?.Value).IsEqualTo(ValueColumn);
    }

    /// <summary>Reads an XML part from the workbook ZIP.</summary>
    /// <param name="archive">Workbook ZIP.</param>
    /// <param name="path">Package part path.</param>
    /// <returns>Parsed document.</returns>
    /// <exception cref="InvalidDataException">The part is absent.</exception>
    private static XDocument ReadPart(ZipArchive archive, string path)
    {
        using var stream = (archive.GetEntry(path) ?? throw new InvalidDataException($"Missing package part: {path}")).Open();
        return XDocument.Load(stream);
    }
}
