// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Exports multiple worksheets after synchronously validating their metadata.</summary>
public static partial class ExcelWorkbook
{
    /// <summary>Package entries reserved for workbook metadata and relationships.</summary>
    private const int WorkbookMetadataEntries = 4;

    /// <summary>Streams a validated snapshot of worksheet definitions into a new XLSX archive.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="sheets">Ordered worksheet definitions with unique names.</param>
    /// <returns>The asynchronous export. Discard partial output if it fails.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number of worksheets exceeds the supported range.</exception>
    /// <exception cref="ArgumentException">The destination or worksheet metadata is invalid.</exception>
    /// <exception cref="ArgumentNullException">A required argument, worksheet, name, or row source is null.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static Task WriteSheetsAsync(Stream stream, IReadOnlyList<ExcelWorksheet> sheets) =>
        WriteSheetsAsync(stream, sheets, CancellationToken.None);

    /// <summary>Streams a validated snapshot of worksheet definitions into a new XLSX archive.</summary>
    /// <param name="stream">Writable destination, left open.</param>
    /// <param name="sheets">Ordered worksheet definitions with unique names.</param>
    /// <param name="cancellationToken">Cancellation for enumeration and output.</param>
    /// <returns>The asynchronous export. Discard partial output if it fails.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number of worksheets exceeds the supported range.</exception>
    /// <exception cref="ArgumentException">The destination or worksheet metadata is invalid.</exception>
    /// <exception cref="ArgumentNullException">A required argument, worksheet, name, or row source is null.</exception>
    public static Task WriteSheetsAsync(Stream stream, IReadOnlyList<ExcelWorksheet> sheets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(sheets);
        ValidateDestination(stream);
        var count = sheets.Count;
        if (count is < 1 or > MaximumEntries - WorkbookMetadataEntries)
        {
            throw new ArgumentOutOfRangeException(nameof(sheets), "Worksheet count exceeds the supported package bounds.");
        }

        var snapshot = new ExcelWorksheet[count];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < count; index++)
        {
            var sheet = sheets[index];
            ArgumentNullException.ThrowIfNull(sheet, nameof(sheets));
            ArgumentNullException.ThrowIfNull(sheet.Name, nameof(sheets));
            ArgumentNullException.ThrowIfNull(sheet.Rows, nameof(sheets));
            ValidateName(sheet.Name);
            if (!names.Add(sheet.Name))
            {
                throw new ArgumentException("Worksheet names must be unique regardless of case.", nameof(sheets));
            }

            snapshot[index] = sheet;
        }

        return WriteCoreAsync(stream, snapshot, cancellationToken);
    }
}
