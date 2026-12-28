// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace ReactiveDB;

/// <summary>Discovers structured Excel tables and streams their data rows.</summary>
public static partial class ExcelWorkbook
{
    /// <summary>Lists worksheet tables in workbook and table-part order.</summary>
    /// <param name="stream">Caller-owned XLSX input.</param>
    /// <returns>Table metadata without evaluating cells.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<IReadOnlyList<ExcelTable>> ReadTablesAsync(Stream stream) => ReadTablesAsync(stream, CancellationToken.None);

    /// <summary>Lists worksheet tables in workbook and table-part order.</summary>
    /// <param name="stream">Caller-owned XLSX input.</param>
    /// <param name="cancellationToken">Cancels package traversal.</param>
    /// <returns>Table metadata without evaluating cells.</returns>
    /// <exception cref="InvalidDataException">Invalid or ambiguous table metadata.</exception>
    public static async Task<IReadOnlyList<ExcelTable>> ReadTablesAsync(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        ValidatePackage(archive);
        var workbook = await LoadAsync(Entry(archive, "xl/workbook.xml"), cancellationToken).ConfigureAwait(false);
        var catalog = await TableCatalogAsync(archive, workbook, cancellationToken).ConfigureAwait(false);
        var result = new ExcelTable[catalog.Count];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = catalog[index].Table;
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Streams unformatted table data without header or totals rows.</summary>
    /// <param name="stream">Caller-owned XLSX input.</param>
    /// <param name="tableName">Case-insensitive display name.</param>
    /// <returns>Rows in declared column order, preserving empty positions.</returns>
    /// <exception cref="KeyNotFoundException">The named table is missing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadTableAsync(Stream stream, string tableName) =>
        ReadTableAsync(stream, tableName, CancellationToken.None);

    /// <summary>Streams unformatted table data without header or totals rows.</summary>
    /// <param name="stream">Caller-owned XLSX input.</param>
    /// <param name="tableName">Case-insensitive display name.</param>
    /// <param name="cancellationToken">Cancels discovery and reading.</param>
    /// <returns>Rows in declared column order, preserving empty positions.</returns>
    /// <exception cref="KeyNotFoundException">The named table is missing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadTableAsync(Stream stream, string tableName, CancellationToken cancellationToken) =>
        TableRows(stream, tableName, false, cancellationToken);

    /// <summary>Streams temporally typed table data without header or totals rows.</summary>
    /// <param name="stream">Caller-owned XLSX input.</param>
    /// <param name="tableName">Case-insensitive display name.</param>
    /// <returns>Rows in declared column order, preserving empty positions.</returns>
    /// <exception cref="KeyNotFoundException">The named table is missing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadTableTypedAsync(Stream stream, string tableName) =>
        ReadTableTypedAsync(stream, tableName, CancellationToken.None);

    /// <summary>Streams temporally typed table data without header or totals rows.</summary>
    /// <param name="stream">Caller-owned XLSX input.</param>
    /// <param name="tableName">Case-insensitive display name.</param>
    /// <param name="cancellationToken">Cancels discovery and reading.</param>
    /// <returns>Rows in declared column order, preserving empty positions.</returns>
    /// <exception cref="KeyNotFoundException">The named table is missing.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<object?[]> ReadTableTypedAsync(Stream stream, string tableName, CancellationToken cancellationToken) =>
        TableRows(stream, tableName, true, cancellationToken);

    /// <summary>Checks arguments before enumeration starts.</summary>
    /// <param name="stream">Caller input.</param>
    /// <param name="tableName">Requested display name.</param>
    /// <param name="typed">Decode temporal styles.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Lazy table rows.</returns>
    private static IAsyncEnumerable<object?[]> TableRows(Stream stream, string tableName, bool typed, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        return ScanRangeAsync(stream, null, tableName, typed, token);
    }

    /// <summary>Locates the body within a validated workbook.</summary>
    /// <param name="archive">Input archive.</param>
    /// <param name="workbook">Workbook metadata.</param>
    /// <param name="name">Requested table.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Worksheet and body bounds. A reversed row interval represents an empty body.</returns>
    /// <exception cref="KeyNotFoundException">Table not found.</exception>
    private static async Task<(ZipArchiveEntry Entry, ExcelRectangle Range)> TableBodyAsync(ZipArchive archive, XElement workbook, string name, CancellationToken token)
    {
        var catalog = await TableCatalogAsync(archive, workbook, token).ConfigureAwait(false);
        foreach (var (table, entry) in catalog)
        {
            if (!table.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var rectangle = ExcelRectangle.Parse(table.Reference).Stored();
            var start = rectangle.Start with { Row = rectangle.Start.Row + table.HeaderRowCount };
            var end = rectangle.End with { Row = rectangle.End.Row - table.TotalsRowCount };
            return (entry, new(start, end));
        }

        throw new KeyNotFoundException("The requested Excel table does not exist.");
    }
}
