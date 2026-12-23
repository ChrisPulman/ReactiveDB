// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB.Tests;

/// <summary>Checks multisheet XLSX package parts independently of the workbook reader.</summary>
public sealed class ExcelSheetPackageTests
{
    /// <summary>Worksheet content type.</summary>
    private const string WorksheetType = "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    /// <summary>Spreadsheet namespace.</summary>
    private static readonly XNamespace Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    /// <summary>Package relationship namespace.</summary>
    private static readonly XNamespace PackageRelations = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Document relationship namespace.</summary>
    private static readonly XNamespace DocumentRelations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Content types namespace.</summary>
    private static readonly XNamespace ContentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";

    /// <summary>Workbook names, worksheet relationships, paths and overrides remain valid under a non-English culture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PackagePartsMatchEverySheet()
    {
        const int sheetCount = 12;
        const int quotedNameIndex = 2;
        const double numericCell = 1.5D;
        var sheets = new ExcelWorksheet[sheetCount];
        for (var index = 0; index < sheets.Length; index++)
        {
            var name = index switch
            {
                0 => "A & B",
                1 => "<Totals>",
                quotedNameIndex => "Say \"yes\"",
                _ => $"Sheet {(index + 1).ToString(CultureInfo.InvariantCulture)}",
            };
            object?[][] rows = [[name, numericCell]];
            sheets[index] = new(name, rows.ToAsyncEnumerable());
        }

        var previous = CultureInfo.CurrentCulture;
        await using var output = new MemoryStream();
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            await ExcelWorkbook.WriteSheetsAsync(output, sheets, CancellationToken.None);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        await AssertPackageAsync(output, sheets);
    }

    /// <summary>Checks package metadata and worksheet contents without the workbook reader.</summary>
    /// <param name="output">Written workbook.</param>
    /// <param name="sheets">Expected sheets in workbook order.</param>
    /// <returns>A task representing the asynchronous assertions.</returns>
    private static async Task AssertPackageAsync(MemoryStream output, ExcelWorksheet[] sheets)
    {
        output.Position = 0;
        await using var archive = new ZipArchive(output, ZipArchiveMode.Read, leaveOpen: true);
        var workbookText = ReadPart(archive, "xl/workbook.xml");
        await Assert.That(workbookText).Contains("A &amp; B");
        await Assert.That(workbookText).Contains("&lt;Totals&gt;");
        await Assert.That(workbookText).Contains("&quot;yes&quot;");
        var workbook = XDocument.Parse(workbookText);
        var declaredSheets = new List<XElement>(workbook.Descendants(Spreadsheet + "sheet"));
        await Assert.That(declaredSheets.Count).IsEqualTo(sheets.Length);
        var relations = Relationships(archive);
        var overrides = Overrides(archive);
        await Assert.That(overrides["/xl/workbook.xml"]).IsEqualTo("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < sheets.Length; index++)
        {
            var ordinal = (index + 1).ToString(CultureInfo.InvariantCulture);
            var entry = declaredSheets[index];
            await Assert.That((string?)entry.Attribute("name")).IsEqualTo(sheets[index].Name);
            await Assert.That((string?)entry.Attribute("sheetId")).IsEqualTo(ordinal);
            var id = (string?)entry.Attribute(DocumentRelations + "id");
            await Assert.That(id).IsNotNull();
            await Assert.That(usedIds.Add(id!)).IsTrue();
            await Assert.That(relations.ContainsKey(id!)).IsTrue();
            var relationship = relations[id!];
            await Assert.That((string?)relationship.Attribute(nameof(Type))).IsEqualTo($"{DocumentRelations.NamespaceName}/worksheet");
            var path = $"xl/worksheets/sheet{ordinal}.xml";
            await Assert.That((string?)relationship.Attribute("Target")).IsEqualTo($"worksheets/sheet{ordinal}.xml");
            await Assert.That(overrides[$"/{path}"]).IsEqualTo(WorksheetType);
            var worksheet = XDocument.Parse(ReadPart(archive, path));
            var cells = new List<XElement>(worksheet.Descendants(Spreadsheet + "c"));
            const int columnCount = 2;
            await Assert.That(cells.Count).IsEqualTo(columnCount);
            await Assert.That(cells[0].Element(Spreadsheet + "is")?.Element(Spreadsheet + "t")?.Value).IsEqualTo(sheets[index].Name);
            await Assert.That(cells[1].Element(Spreadsheet + "v")?.Value).IsEqualTo("1.5");
        }
    }

    /// <summary>Indexes workbook relationships by ID.</summary>
    /// <param name="archive">Workbook ZIP.</param>
    /// <returns>Relationship elements indexed by ID.</returns>
    private static Dictionary<string, XElement> Relationships(ZipArchive archive)
    {
        var result = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var element in XDocument.Parse(ReadPart(archive, "xl/_rels/workbook.xml.rels")).Descendants(PackageRelations + "Relationship"))
        {
            result.Add((string)element.Attribute("Id")!, element);
        }

        return result;
    }

    /// <summary>Indexes content-type overrides by package path.</summary>
    /// <param name="archive">Workbook ZIP.</param>
    /// <returns>Declared content types indexed by path.</returns>
    private static Dictionary<string, string> Overrides(ZipArchive archive)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in XDocument.Parse(ReadPart(archive, "[Content_Types].xml")).Descendants(ContentTypes + "Override"))
        {
            result.Add((string)element.Attribute("PartName")!, (string)element.Attribute("ContentType")!);
        }

        return result;
    }

    /// <summary>Reads a ZIP entry as UTF-8 XML.</summary>
    /// <param name="archive">Workbook ZIP.</param>
    /// <param name="path">Package part path.</param>
    /// <returns>XML content.</returns>
    /// <exception cref="InvalidDataException">The requested part is missing.</exception>
    private static string ReadPart(ZipArchive archive, string path)
    {
        using var stream = (archive.GetEntry(path) ?? throw new InvalidDataException($"Missing part: {path}")).Open();
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
