// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks table header coordinate boundaries and package overhead limits.</summary>
public sealed class ExcelTableExportBoundsTests
{
    /// <summary>Maximum previously supported plain worksheet count.</summary>
    private const int PlainSheetLimit = 4_091;

    /// <summary>Export table name.</summary>
    private const string TableName = "Sensors";

    /// <summary>Header-only tables discover the correct final Excel column at each alphabetic boundary.</summary>
    /// <param name="width">Header column count.</param>
    /// <param name="lastColumn">Expected final column letters.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, "A")]
    [Arguments(26, "Z")]
    [Arguments(27, "AA")]
    [Arguments(702, "ZZ")]
    [Arguments(703, "AAA")]
    [Arguments(16_384, "XFD")]
    public async Task HeaderOnlyReferencesRespectColumnBoundaries(int width, string lastColumn)
    {
        var columns = new string[width];
        for (var index = 0; index < width; index++)
        {
            columns[index] = $"Field{index}";
        }

        ExcelWorksheet[] sheets = [new("Data", Empty()) { Table = new(TableName, columns) }];
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None);
        stream.Position = 0;
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(tables[0].Name).IsEqualTo(TableName);
        await Assert.That(tables[0].Reference).IsEqualTo($"A1:{lastColumn}1");
        await Assert.That(tables[0].Columns.Count).IsEqualTo(width);
        await Assert.That(tables[0].Columns[0]).IsEqualTo(columns[0]);
        await Assert.That(tables[0].Columns[^1]).IsEqualTo(columns[^1]);
        await Assert.That(tables[0].HeaderRowCount).IsEqualTo(1);
        await Assert.That(tables[0].TotalsRowCount).IsEqualTo(0);
    }

    /// <summary>Extra relationship and table parts invalidate a workbook that otherwise fits the plain-sheet limit.</summary>
    /// <param name="typed">Whether to invoke typed export.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TableOverheadIsIncludedBeforeWriting(bool typed)
    {
        var started = false;
        var rows = ObservedEmpty();
        var sheets = new ExcelWorksheet[PlainSheetLimit];
        for (var index = 0; index < sheets.Length; index++)
        {
            sheets[index] = new($"S{index}", rows);
        }

        sheets[0] = sheets[0] with { Table = new(TableName, ["Id"]) };
        await using var stream = new MemoryStream();
        await Assert.That(() => typed
            ? ExcelWorkbook.WriteSheetsTypedAsync(stream, sheets, CancellationToken.None)
            : ExcelWorkbook.WriteSheetsAsync(stream, sheets, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(started).IsFalse();
        await Assert.That(stream.Length).IsEqualTo(0L);

        async IAsyncEnumerable<object?[]> ObservedEmpty()
        {
            started = true;
            await Task.CompletedTask;
            yield break;
        }
    }

    /// <summary>Provides no data rows for a header-only table.</summary>
    /// <returns>Empty asynchronous row sequence.</returns>
    private static async IAsyncEnumerable<object?[]> Empty()
    {
        await Task.CompletedTask;
        yield break;
    }
}
