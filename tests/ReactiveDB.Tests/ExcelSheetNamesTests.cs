// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Xml.Linq;

namespace ReactiveDB.Tests;

/// <summary>Checks exact worksheet names and literal text through public workbook APIs.</summary>
public sealed class ExcelSheetNamesTests
{
    /// <summary>Names exercising XML escaping, Unicode, apostrophes and Excel escape markers.</summary>
    private static readonly string[] Names = ["A&B<sheet>\"", "emoji 😀", "O'Brien", "_x0041_", "_x005F_x0041_", "=literal"];

    /// <summary>Literal strings that must never create workbook markup or formulas.</summary>
    private static readonly object?[] Values =
    [
        "<cell>&\"' 😀", "</t></is></c><f>1+1</f><c><is><t>", "=SUM(1,2)", "+1+2", "-1+2", "@SUM(A1)", "_x0041_", "_x005F_x0041_",
    ];

    /// <summary>Discovery and physical reads preserve every worksheet name and text cell exactly.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NamesAndLiteralContentRoundTripWithoutInjection()
    {
        var sheets = new List<ExcelWorksheet>();
        foreach (var name in Names)
        {
            sheets.Add(new(name, Rows()));
        }

        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None);
        stream.Position = 0;
        var discovered = await ExcelWorkbook.ReadSheetNamesAsync(stream, CancellationToken.None);
        await Assert.That(discovered.Count).IsEqualTo(Names.Length);
        for (var index = 0; index < Names.Length; index++)
        {
            await Assert.That(discovered[index]).IsEqualTo(Names[index]);
        }

        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadAllAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Names.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index].SheetName).IsEqualTo(Names[index]);
            await Assert.That(rows[index].Values.Length).IsEqualTo(Values.Length);
            for (var column = 0; column < Values.Length; column++)
            {
                await Assert.That(rows[index].Values[column]).IsEqualTo(Values[column]);
            }
        }

        stream.Position = 0;
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        foreach (var entry in archive.Entries)
        {
            if (!entry.FullName.EndsWith(".xml", StringComparison.Ordinal))
            {
                continue;
            }

            await using var input = await entry.OpenAsync(CancellationToken.None);
            var document = await XDocument.LoadAsync(input, LoadOptions.None, CancellationToken.None);
            foreach (var element in document.Descendants())
            {
                await Assert.That(element.Name.LocalName == "f").IsFalse();
            }
        }
    }

    /// <summary>Provides one physical row of literal strings.</summary>
    /// <returns>Worksheet rows.</returns>
    private static async IAsyncEnumerable<object?[]> Rows()
    {
        await Task.CompletedTask;
        yield return (object?[])Values.Clone();
    }
}
