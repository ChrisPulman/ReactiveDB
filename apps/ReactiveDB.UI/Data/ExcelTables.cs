// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data;

/// <summary>Finds and reads the tables that people create in Excel with "Format as Table".</summary>
internal static class ExcelTables
{
    /// <summary>Largest amount of worksheet text that is searched for tables while a file opens, which takes a few seconds.</summary>
    private const long MaximumText = 512L * 1024 * 1024;

    /// <summary>Folder of the tables in a workbook.</summary>
    private const string TableFolder = "xl/tables/";

    /// <summary>Folder of the worksheets in a workbook.</summary>
    private const string SheetFolder = "xl/worksheets/";

    /// <summary>Lists the tables that show something else than their worksheet.</summary>
    /// <param name="stream">Workbook.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Tables, or none when they are damaged or the workbook is very large.</returns>
    internal static async Task<IReadOnlyList<ExcelTable>> FindAsync(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            if (!await HasTablesAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                return [];
            }

            stream.Position = 0;
            var tables = new List<ExcelTable>();
            foreach (var table in await ExcelWorkbook.ReadTablesAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                if (!IsWholeSheet(table))
                {
                    tables.Add(table);
                }
            }

            return tables;
        }
        catch (InvalidDataException)
        {
            // Damaged tables do not prevent the worksheets from being read.
            return [];
        }
    }

    /// <summary>Reads the rows of a table with its column names. Its total row is left out.</summary>
    /// <param name="path">Workbook path.</param>
    /// <param name="name">Table name.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Named rows.</returns>
    /// <exception cref="InvalidDataException">The table does not exist any more.</exception>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(string path, string name, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, cancellationToken).ConfigureAwait(false);
        var columns = SqlName.SimpleAll(Named(tables, name).Columns);
        stream.Position = 0;
        await foreach (var row in ExcelWorkbook.ReadTableTypedAsync(stream, name, cancellationToken).ConfigureAwait(false))
        {
            var values = new Dictionary<string, object?>(columns.Length, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < columns.Length; index++)
            {
                values.Add(columns[index], index < row.Length ? row[index] : null);
            }

            yield return values;
        }
    }

    /// <summary>Finds a table.</summary>
    /// <param name="tables">Tables of the workbook.</param>
    /// <param name="name">Table name.</param>
    /// <returns>The table.</returns>
    /// <exception cref="InvalidDataException">The table does not exist any more.</exception>
    private static ExcelTable Named(IReadOnlyList<ExcelTable> tables, string name)
    {
        foreach (var table in tables)
        {
            if (table.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return table;
            }
        }

        throw new InvalidDataException($"The workbook has no table named {name} any more. Refresh the source.");
    }

    /// <summary>Checks the list of files in the workbook, so that a workbook without tables opens at once.</summary>
    /// <param name="stream">Workbook.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Whether there are tables that can be found quickly.</returns>
    private static async Task<bool> HasTablesAsync(Stream stream, CancellationToken cancellationToken)
    {
        stream.Position = 0;
        await using var archive = await ZipArchive.CreateAsync(stream, ZipArchiveMode.Read, true, null, cancellationToken).ConfigureAwait(false);
        var (hasTables, text) = (false, 0L);
        foreach (var entry in archive.Entries)
        {
            hasTables |= entry.FullName.StartsWith(TableFolder, StringComparison.OrdinalIgnoreCase);
            text += entry.FullName.StartsWith(SheetFolder, StringComparison.OrdinalIgnoreCase) ? entry.Length : 0;
        }

        return hasTables && text <= MaximumText;
    }

    /// <summary>Checks whether a worksheet was made for one table, as the export of this application does.</summary>
    /// <param name="table">Table.</param>
    /// <returns>Whether the worksheet already shows the same rows under the same name.</returns>
    private static bool IsWholeSheet(ExcelTable table) =>
        table is { HeaderRowCount: 1, TotalsRowCount: 0 }
        && table.Reference.StartsWith("A1:", StringComparison.OrdinalIgnoreCase)
        && SqlName.Simple(table.Name, string.Empty).Equals(SqlName.Simple(table.SheetName, string.Empty), StringComparison.OrdinalIgnoreCase);
}
