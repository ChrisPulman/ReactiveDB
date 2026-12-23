// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks structured table export and typed readback in Native AOT.</summary>
internal static class ExcelTableExportChecks
{
    /// <summary>Exported table name.</summary>
    private const string TableName = "Sensors";

    /// <summary>Worksheet containing the table.</summary>
    private const string SheetName = "Readings";

    /// <summary>Expected table data row count.</summary>
    private const int DataRows = 2;

    /// <summary>Fixture calendar year.</summary>
    private const int Year = 2024;

    /// <summary>Round-trips mixed ordinary and table worksheets, generated headers and temporal data.</summary>
    /// <returns>Whether exported metadata and data-only reads preserve the fixture.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        await using var stream = new MemoryStream();
        ExcelWorksheet[] sheets =
        [
            new(nameof(Notes), Notes()),
            new(SheetName, Data()) { Table = new(TableName, ["Id", "Day"]) },
        ];
        await ExcelWorkbook.WriteSheetsTypedAsync(stream, sheets, CancellationToken.None).ConfigureAwait(false);
        if (!stream.CanWrite)
        {
            return false;
        }

        stream.Position = 0;
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None).ConfigureAwait(false);
        if (tables.Count != 1 || !MatchesTable(tables[0]))
        {
            return false;
        }

        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadTableTypedAsync(stream, TableName, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (!MatchesRows(rows))
        {
            return false;
        }

        stream.Position = 0;
        var notes = await ExcelWorkbook.ReadAsync(stream, nameof(Notes), CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return notes.Length == 1 && Equals(notes[0], "ordinary worksheet") && stream.CanRead;
    }

    /// <summary>Checks the exported table definition.</summary>
    /// <param name="table">Discovered table.</param>
    /// <returns>Whether the metadata describes the fixture.</returns>
    private static bool MatchesTable(ExcelTable table) =>
        table.Name == TableName && table.SheetName == SheetName && table.Reference == "A1:B3"
        && table.HeaderRowCount == 1 && table.TotalsRowCount == 0
        && table.Columns is ["Id", "Day"];

    /// <summary>Checks the typed data body.</summary>
    /// <param name="rows">Table data without headers.</param>
    /// <returns>Whether dates and missing cells were retained.</returns>
    private static bool MatchesRows(object?[][] rows) =>
        rows is [[1M, DateOnly day], [(decimal)DataRows, null]] && day == new DateOnly(Year, 1, 1);

    /// <summary>Supplies a table's data without its generated header.</summary>
    /// <returns>Typed data rows.</returns>
    private static async IAsyncEnumerable<object?[]> Data()
    {
        await Task.CompletedTask;
        yield return [1, new DateOnly(Year, 1, 1)];
        yield return [DataRows, null];
    }

    /// <summary>Supplies an ordinary worksheet beside the structured table.</summary>
    /// <returns>Ordinary rows.</returns>
    private static async IAsyncEnumerable<object?[]> Notes()
    {
        await Task.CompletedTask;
        yield return ["ordinary worksheet"];
    }
}
#endif
