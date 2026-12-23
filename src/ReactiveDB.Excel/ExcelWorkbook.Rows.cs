// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams physical rows in workbook order.</summary>
public static partial class ExcelWorkbook
{
    /// <summary>Reads all worksheets in one pass through the workbook, leaving the source open.</summary>
    /// <param name="stream">Readable XLSX archive.</param>
    /// <returns>Rows with their worksheet names. Empty sheets yield no rows.</returns>
    /// <exception cref="ArgumentNullException">The input stream is null.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<ExcelSheetRow> ReadAllAsync(Stream stream) =>
        ReadAllAsync(stream, CancellationToken.None);

    /// <summary>Reads all worksheets in one pass through the workbook, leaving the source open.</summary>
    /// <param name="stream">Readable XLSX archive.</param>
    /// <param name="cancellationToken">Cancellation for the entire scan.</param>
    /// <returns>Rows with their worksheet names. Empty sheets yield no rows.</returns>
    /// <exception cref="ArgumentNullException">The input stream is null.</exception>
    public static IAsyncEnumerable<ExcelSheetRow> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return ReadWorkbookAsync(stream, cancellationToken);
    }

    /// <summary>Shares the relationship index and string table across the ordered scan.</summary>
    /// <param name="stream">Caller-owned XLSX archive.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Physical worksheet rows.</returns>
    private static async IAsyncEnumerable<ExcelSheetRow> ReadWorkbookAsync(Stream stream, [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        ValidatePackage(archive);
        var sheets = await ResolveSheetsAsync(archive, token).ConfigureAwait(false);
        var strings = await SharedStringsAsync(archive, token).ConfigureAwait(false);
        foreach (var sheet in sheets)
        {
            token.ThrowIfCancellationRequested();
            await foreach (var values in ReadRowsAsync(sheet.Entry, (strings, token)).ConfigureAwait(false))
            {
                yield return new(sheet.Name, values);
            }
        }
    }
}
