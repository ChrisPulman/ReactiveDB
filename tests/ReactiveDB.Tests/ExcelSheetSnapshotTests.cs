// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks workbook writing snapshots worksheet descriptors before enumerating rows.</summary>
public sealed class ExcelSheetSnapshotTests
{
    /// <summary>Original first sheet name.</summary>
    private const string FirstName = "First";

    /// <summary>Original later sheet name.</summary>
    private const string LaterName = "Later";

    /// <summary>Expected original sheet and row count.</summary>
    private const int SheetCount = 2;

    /// <summary>Caller changes made while the first row stream is gated cannot replace later names or row sources.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LaterCallerListMutationsDoNotAlterWorkbook()
    {
        var replacementEnumerated = false;
        List<ExcelWorksheet> sheets = [];
        sheets.Add(new(FirstName, GatedRows()));
        sheets.Add(new(LaterName, Rows("original later")));
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None);
        await Assert.That(replacementEnumerated).IsFalse();
        stream.Position = 0;
        var names = await ExcelWorkbook.ReadSheetNamesAsync(stream, CancellationToken.None);
        await Assert.That(names.Count).IsEqualTo(SheetCount);
        await Assert.That(names[0]).IsEqualTo(FirstName);
        await Assert.That(names[1]).IsEqualTo(LaterName);
        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadAllAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(SheetCount);
        await Assert.That(rows[0].SheetName).IsEqualTo(FirstName);
        await Assert.That(rows[0].Values[0]).IsEqualTo("original first");
        await Assert.That(rows[1].SheetName).IsEqualTo(LaterName);
        await Assert.That(rows[1].Values[0]).IsEqualTo("original later");

        async IAsyncEnumerable<object?[]> GatedRows()
        {
            await Task.Yield();
            sheets[0] = new("Replaced first", ReplacementRows(() => replacementEnumerated = true));
            sheets[1] = new("Replaced later", ReplacementRows(() => replacementEnumerated = true));
            sheets.Add(new("Added", ReplacementRows(() => replacementEnumerated = true)));
            yield return ["original first"];
        }
    }

    /// <summary>Supplies an unchanged original later row stream.</summary>
    /// <param name="value">Cell value.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<object?[]> Rows(string value)
    {
        await Task.CompletedTask;
        yield return [value];
    }

    /// <summary>Detects accidental enumeration of a replacement descriptor.</summary>
    /// <param name="started">Enumeration observer.</param>
    /// <returns>Replacement rows.</returns>
    private static async IAsyncEnumerable<object?[]> ReplacementRows(Action started)
    {
        started();
        await Task.CompletedTask;
        yield return ["replacement"];
    }
}
