// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB.Tests;

/// <summary>Checks workbook export arguments and worksheet names.</summary>
public sealed class ExcelExportArgumentTests
{
    /// <summary>Rejects each required argument when it is null.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNullArguments()
    {
        await using var output = new MemoryStream();
        var rows = AsyncEnumerable.Empty<object?[]>();
        await Assert.That(async () => await ExcelWorkbook.WriteAsync(null!, rows, "Data")).Throws<ArgumentNullException>();
        await Assert.That(async () => await ExcelWorkbook.WriteAsync(output, null!, "Data")).Throws<ArgumentNullException>();
        await Assert.That(async () => await ExcelWorkbook.WriteAsync(output, rows, null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects names that Excel does not permit for a worksheet.</summary>
    /// <param name="name">Invalid worksheet name.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("12345678901234567890123456789012")]
    [Arguments("'Data")]
    [Arguments("Data'")]
    [Arguments("a:b")]
    [Arguments("a\\b")]
    [Arguments("a/b")]
    [Arguments("a?b")]
    [Arguments("a*b")]
    [Arguments("a[b")]
    [Arguments("a]b")]
    public async Task RejectsInvalidSheetName(string name)
    {
        await using var output = new MemoryStream();
        await Assert.That(async () => await ExcelWorkbook.WriteAsync(output, AsyncEnumerable.Empty<object?[]>(), name)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a stream that cannot be written.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsReadOnlyStream()
    {
        await using var output = new MemoryStream([], writable: false);
        await Assert.That(async () => await ExcelWorkbook.WriteAsync(output, AsyncEnumerable.Empty<object?[]>(), "Data")).Throws<ArgumentException>();
    }

    /// <summary>Preserves valid names, including XML-sensitive characters, in the workbook.</summary>
    /// <param name="sheetName">Valid worksheet name.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("1234567890123456789012345678901")]
    [Arguments("O'Brien")]
    [Arguments("Sales & \"Costs\"")]
    public async Task PreservesValidSheetName(string sheetName)
    {
        await using var output = new MemoryStream();
        await ExcelWorkbook.WriteAsync(output, AsyncEnumerable.Empty<object?[]>(), sheetName);
        output.Position = 0;
        await using var archive = new ZipArchive(output, ZipArchiveMode.Read, leaveOpen: true);
        var entry = archive.GetEntry("xl/workbook.xml")!;
        await using var xml = await entry.OpenAsync(CancellationToken.None);
        var workbook = await XDocument.LoadAsync(xml, LoadOptions.None, CancellationToken.None);
        XNamespace spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var sheet = workbook.Root!.Element(spreadsheet + "sheets")!.Element(spreadsheet + "sheet")!;
        await Assert.That((string?)sheet.Attribute("name")).IsEqualTo(sheetName);
    }
}
