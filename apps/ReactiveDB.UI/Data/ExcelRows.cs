// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Files;

namespace ReactiveDB.UI.Data;

/// <summary>Reads worksheets and named ranges as named rows with dates, times and numbers.</summary>
internal static class ExcelRows
{
    /// <summary>Format name shown in the explorer.</summary>
    private const string Format = "Excel";

    /// <summary>Lists the worksheets, tables and named ranges of a workbook.</summary>
    /// <param name="path">Workbook path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>One relation for each of them.</returns>
    internal static async Task<IReadOnlyList<FileRelation>> RelationsAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        var sheets = await ExcelWorkbook.ReadSheetNamesAsync(stream, cancellationToken).ConfigureAwait(false);
        var parts = new List<(string Name, string Detail, FileOrigin Origin)>(sheets.Count);
        foreach (var sheet in sheets)
        {
            parts.Add((sheet, sheet, new(FileKind.Excel, path) { Sheet = sheet }));
        }

        foreach (var table in await ExcelTables.FindAsync(stream, cancellationToken).ConfigureAwait(false))
        {
            parts.Add((table.Name, $"table {Place(table.SheetName, table.Reference)}", new(FileKind.Excel, path) { Sheet = table.SheetName, Range = table.Reference, Table = table.Name }));
        }

        foreach (var (name, sheet, range) in await RangesAsync(stream, cancellationToken).ConfigureAwait(false))
        {
            parts.Add((name, Place(sheet, range), new(FileKind.Excel, path) { Sheet = sheet, Range = range }));
        }

        var names = SqlName.SimpleAll(parts.ConvertAll(static part => part.Name));
        var result = new FileRelation[names.Length];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = FileRelation.Decoded(names[index], $"{Format} · {parts[index].Detail}", parts[index].Origin);
        }

        return result;
    }

    /// <summary>Uses a first row of text as column names, or generates names when it holds data.</summary>
    /// <param name="path">Workbook path.</param>
    /// <param name="sheet">Exact worksheet name.</param>
    /// <param name="range">Cells to read, or null for the whole worksheet.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Named rows.</returns>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        string path,
        string sheet,
        string? range,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        var rows = range is null
            ? ExcelWorkbook.ReadTypedAsync(stream, sheet, cancellationToken)
            : ExcelWorkbook.ReadRangeTypedAsync(stream, range, sheet, cancellationToken);
        string[]? names = null;
        await foreach (var row in rows.ConfigureAwait(false))
        {
            if (names is null && IsHeader(row))
            {
                names = SqlName.SimpleAll(Array.ConvertAll(row, static value => value as string ?? string.Empty));
                continue;
            }

            names = Extend(names ?? [], row.Length);
            var values = new Dictionary<string, object?>(row.Length, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < row.Length; index++)
            {
                values.Add(names[index], row[index]);
            }

            yield return values;
        }
    }

    /// <summary>Writes the place of cells.</summary>
    /// <param name="sheet">Worksheet.</param>
    /// <param name="range">Cells.</param>
    /// <returns>Text such as Sheet1!B1:B3.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Place(string sheet, string range) => $"{sheet}!{range.Replace("$", string.Empty, StringComparison.Ordinal)}";

    /// <summary>Lists the visible names that stand for a rectangle of cells.</summary>
    /// <param name="stream">Workbook.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Names with their worksheet and cells.</returns>
    private static async Task<List<(string Name, string Sheet, string Range)>> RangesAsync(FileStream stream, CancellationToken cancellationToken)
    {
        var ranges = new List<(string Name, string Sheet, string Range)>();
        try
        {
            stream.Position = 0;
            foreach (var name in await ExcelWorkbook.ReadDefinedNamesAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                var isUserName = !name.IsHidden && !name.Name.StartsWith("_xlnm.", StringComparison.OrdinalIgnoreCase);
                if (isUserName && name.TryGetRange(out var sheet, out var range))
                {
                    ranges.Add((name.Name, sheet, range));
                }
            }
        }
        catch (InvalidDataException)
        {
            // Damaged names do not prevent the worksheets from being read.
        }

        return ranges;
    }

    /// <summary>Reports whether the first row names the columns.</summary>
    /// <param name="row">First row.</param>
    /// <returns>Whether it holds text and no other values.</returns>
    private static bool IsHeader(object?[] row) =>
        Array.TrueForAll(row, static value => value is null or string) && Array.Exists(row, static value => value is string { Length: > 0 });

    /// <summary>Adds generated names for cells to the right of the header.</summary>
    /// <param name="names">Known names.</param>
    /// <param name="width">Required count.</param>
    /// <returns>At least the required number of distinct names.</returns>
    private static string[] Extend(string[] names, int width)
    {
        if (names.Length >= width)
        {
            return names;
        }

        var extended = new string[width];
        for (var index = 0; index < width; index++)
        {
            extended[index] = index < names.Length ? names[index] : $"column{index + 1}";
        }

        return SqlName.SimpleAll(extended);
    }
}
