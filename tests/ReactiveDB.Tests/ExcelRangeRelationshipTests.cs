// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks range readers reject unresolved or external worksheet relationships.</summary>
public sealed class ExcelRangeRelationshipTests
{
    /// <summary>Workbook metadata package part.</summary>
    private const string WorkbookPart = "xl/workbook.xml";

    /// <summary>Workbook relationships package part.</summary>
    private const string RelationshipsPart = "xl/_rels/workbook.xml.rels";

    /// <summary>A sheet without its relationship identifier cannot be resolved for range reading.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MissingSheetRelationshipIdIsRejected()
    {
        await using var stream = ExcelRangeFixture.Create("<row r='1'><c r='A1'><v>1</v></c></row>");
        ReplacePart(stream, WorkbookPart, "<workbook><sheets><sheet name='Data'/></sheets></workbook>");
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, "A1").ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>A missing relationship entry or package part cannot silently select another sheet.</summary>
    /// <param name="removePart">Whether to remove the relationships part entirely.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MissingRelationshipIsRejected(bool removePart)
    {
        await using var stream = ExcelRangeFixture.Create(string.Empty);
        ReplacePart(stream, RelationshipsPart, removePart ? null : "<Relationships/>");
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, "A1").ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Relationships must have an explicit target.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MissingTargetIsRejected()
    {
        await using var stream = ExcelRangeFixture.Create(string.Empty);
        ReplacePart(stream, RelationshipsPart, "<Relationships><Relationship Id='r1'/></Relationships>");
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, "A1").ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>External worksheet targets remain rejected even if an internal worksheet also exists.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExternalWorksheetTargetIsRejected()
    {
        await using var stream = ExcelRangeFixture.Create(string.Empty);
        ReplacePart(
            stream,
            RelationshipsPart,
            "<Relationships><Relationship Id='r1' Target='https://example.invalid/sheet.xml' TargetMode='External'/></Relationships>");
        await Assert.That(async () => await ExcelWorkbook.ReadRangeAsync(stream, "A1").ToArrayAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Updates only the selected fixture package part and closes the archive before reading.</summary>
    /// <param name="stream">Seekable fixture container.</param>
    /// <param name="path">Package part to replace.</param>
    /// <param name="xml">Replacement content or null to remove.</param>
    private static void ReplacePart(MemoryStream stream, string path, string? xml)
    {
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(path)!.Delete();
            if (xml is not null)
            {
                using var output = archive.CreateEntry(path).Open();
                using var writer = new StreamWriter(output);
                writer.Write(xml);
            }
        }

        stream.Position = 0;
    }
}
