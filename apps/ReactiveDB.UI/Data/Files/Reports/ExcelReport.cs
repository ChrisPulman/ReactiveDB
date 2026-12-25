// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes a workbook.</summary>
internal static class ExcelReport
{
    /// <summary>Heading of the name of a worksheet.</summary>
    private const string Sheet = "Worksheet";

    /// <summary>Reads the names of worksheets and ranges.</summary>
    /// <param name="origin">Workbook, and the cells of the relation.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Overview, worksheets and names.</returns>
    internal static async Task<FileReport> ReadAsync(FileOrigin origin, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(origin.Path);
        var sheets = await ExcelWorkbook.ReadSheetNamesAsync(stream, cancellationToken).ConfigureAwait(false);
        stream.Position = 0;
        var names = await ExcelWorkbook.ReadDefinedNamesAsync(stream, cancellationToken).ConfigureAwait(false);
        var facts = FileReports.File(origin.Path, "Excel");
        facts.AddRange(
        [
            (Sheet, origin.Sheet),
            ("Table", origin.Table),
            ("Cells", origin.Range?.Replace("$", string.Empty, StringComparison.Ordinal) ?? "Whole worksheet"),
            ("Worksheets in the file", (long)sheets.Count),
            ("Names in the file", (long)names.Count),
        ]);
        return new(
            facts,
            [
                FileList.Later("Worksheets", (progress, token) => MeasureAsync(origin.Path, sheets, progress, token)),
                FileList.Later("Tables", (_, token) => TablesAsync(origin.Path, token)),
                Names(names),
            ]);
    }

    /// <summary>Reads every worksheet to find how many cells are in use.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="sheets">Worksheets in tab order.</param>
    /// <param name="progress">Receives the current worksheet.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The list.</returns>
    private static async Task<FileList> MeasureAsync(string path, IReadOnlyList<string> sheets, IProgress<string> progress, CancellationToken cancellationToken)
    {
        const int step = 10_000;
        var sizes = new Dictionary<string, (long Rows, int Columns)>(StringComparer.OrdinalIgnoreCase);
        await using var stream = TableFiles.OpenShared(path);
        await foreach (var row in ExcelWorkbook.ReadAllAsync(stream, cancellationToken).ConfigureAwait(false))
        {
            var (rows, columns) = sizes.GetValueOrDefault(row.SheetName);
            rows++;
            sizes[row.SheetName] = (rows, Math.Max(columns, Array.FindLastIndex(row.Values, static value => value is not null) + 1));
            if (rows % step == 0)
            {
                progress.Report($"{row.SheetName}: {StatusText.Rows(rows)}");
            }
        }

        var result = new object?[sheets.Count][];
        for (var index = 0; index < result.Length; index++)
        {
            var (rows, columns) = sizes.GetValueOrDefault(sheets[index]);
            result[index] = [sheets[index], rows, (long)columns, columns == 0 ? "Empty" : $"A to {Letters(columns)}"];
        }

        return new("Worksheets", [Sheet, "Rows with cells", "Columns", "Columns in use"], result);
    }

    /// <summary>Lists the tables. All worksheets are searched for them.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The list.</returns>
    private static async Task<FileList> TablesAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, cancellationToken).ConfigureAwait(false);
        var rows = new object?[tables.Count][];
        for (var index = 0; index < rows.Length; index++)
        {
            var table = tables[index];
            rows[index] = [table.Name, table.SheetName, table.Reference, string.Join(", ", table.Columns), table.TotalsRowCount == 0 ? "No" : "Yes"];
        }

        return new("Tables", ["Table", Sheet, "Cells", "Columns", "Has a total row"], rows);
    }

    /// <summary>Lists the names.</summary>
    /// <param name="names">Definitions.</param>
    /// <returns>The list.</returns>
    private static FileList Names(IReadOnlyList<ExcelDefinedName> names)
    {
        var rows = new object?[names.Count][];
        for (var index = 0; index < rows.Length; index++)
        {
            var name = names[index];
            rows[index] = [name.Name, name.Expression, name.Scope ?? "Whole workbook", name.IsHidden ? "Yes" : "No", name.TryGetRange(out _, out _) ? "Yes" : "No, it is not a fixed range"];
        }

        return new("Names", ["Name", "Refers to", "Valid in", "Hidden", "Can be read as a table"], rows);
    }

    /// <summary>Writes a column number the way spreadsheets do.</summary>
    /// <param name="column">Number, starting with one.</param>
    /// <returns>Letters.</returns>
    private static string Letters(int column)
    {
        const int letters = 26;
        var text = string.Empty;
        for (var rest = column; rest > 0; rest = (rest - 1) / letters)
        {
            text = $"{(char)('A' + ((rest - 1) % letters))}{text}";
        }

        return text;
    }
}
