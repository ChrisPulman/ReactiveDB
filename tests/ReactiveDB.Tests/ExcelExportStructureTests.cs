// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB.Tests;

/// <summary>Validates exported workbook XML independently of the workbook reader.</summary>
public sealed class ExcelExportStructureTests
{
    /// <summary>Preserves formula-like text and declares the worksheet package parts.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task WritesLiteralStringsAndValidPackageRelationships()
    {
        string[] values = ["=1+1", "+SUM(A1:A2)", "-1+2", "@SUM(A1:A2)"];
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, Rows(values));
        stream.Position = 0;
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        XNamespace spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace documentRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace contentTypes = "http://schemas.openxmlformats.org/package/2006/content-types";
        var workbook = ReadPart(archive, "xl/workbook.xml");
        var sheet = new List<XElement>(workbook.Descendants(spreadsheet + "sheet"))[0];
        var relationshipId = (string?)sheet.Attribute(documentRelationships + "id");
        await Assert.That(relationshipId).IsNotNull();
        XElement? relationship = null;
        foreach (var candidate in ReadPart(archive, "xl/_rels/workbook.xml.rels").Descendants(relationships + "Relationship"))
        {
            if ((string?)candidate.Attribute("Id") != relationshipId)
            {
                continue;
            }

            relationship = candidate;
            break;
        }

        await Assert.That(relationship).IsNotNull();
        await Assert.That((string?)relationship!.Attribute(nameof(Type))).IsEqualTo($"{documentRelationships.NamespaceName}/worksheet");
        var target = (string?)relationship!.Attribute("Target");
        await Assert.That(target).IsNotNull();
        var worksheetPath = new Uri(new Uri("https://package.invalid/xl/workbook.xml"), target!).AbsolutePath.TrimStart('/');
        var worksheet = ReadPart(archive, worksheetPath);
        await Assert.That(new List<XElement>(worksheet.Descendants(spreadsheet + "f")).Count > 0).IsFalse();
        var cells = new List<XElement>(worksheet.Descendants(spreadsheet + "c"));
        await Assert.That(cells.Count).IsEqualTo(values.Length);
        for (var index = 0; index < values.Length; index++)
        {
            await Assert.That((string?)cells[index].Attribute("t")).IsEqualTo("inlineStr");
            await Assert.That(cells[index].Element(spreadsheet + "is")?.Element(spreadsheet + "t")?.Value).IsEqualTo(values[index]);
        }

        var worksheetDeclared = false;
        var workbookDeclared = false;
        foreach (var declaration in ReadPart(archive, "[Content_Types].xml").Descendants(contentTypes + "Override"))
        {
            var partName = (string?)declaration.Attribute("PartName");
            var contentType = (string?)declaration.Attribute("ContentType");
            worksheetDeclared |= partName == $"/{worksheetPath}" && contentType == "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";
            workbookDeclared |= partName == "/xl/workbook.xml" && contentType == "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
        }

        await Assert.That(worksheetDeclared).IsTrue();
        await Assert.That(workbookDeclared).IsTrue();
    }

    /// <summary>Reads an XML package part directly from its ZIP entry.</summary>
    /// <param name="archive">Workbook package.</param>
    /// <param name="path">Part path.</param>
    /// <returns>The parsed XML document.</returns>
    /// <exception cref="InvalidDataException">The requested package part is missing.</exception>
    private static XDocument ReadPart(ZipArchive archive, string path)
    {
        using var stream = (archive.GetEntry(path) ?? throw new InvalidDataException($"Missing package part: {path}")).Open();
        return XDocument.Load(stream);
    }

    /// <summary>Produces a single row of literal text.</summary>
    /// <param name="values">Literal cell values.</param>
    /// <returns>The asynchronous row sequence.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(string[] values)
    {
        await Task.CompletedTask;
        var row = new object?[values.Length];
        Array.Copy(values, row, values.Length);
        yield return row;
    }
}
