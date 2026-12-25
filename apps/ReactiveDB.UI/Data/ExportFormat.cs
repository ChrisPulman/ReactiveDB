// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>A file format that can store results.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Extension">File extension including the period.</param>
/// <param name="WriteAsync">Writes every row and leaves the stream open.</param>
internal sealed record ExportFormat(string Name, string Extension, Func<ResultSet, Stream, CancellationToken, Task> WriteAsync)
{
    /// <summary>Gets the supported formats in display order.</summary>
    internal static IReadOnlyList<ExportFormat> All { get; } =
    [
        new("CSV", ".csv", TextExport.CsvAsync),
        new("JSON", ".json", TextExport.JsonAsync),
        new("JSON Lines", ".jsonl", TextExport.JsonLinesAsync),
        new("Excel workbook", ".xlsx", TypedExport.ExcelAsync),
        new(nameof(Parquet), ".parquet", TypedExport.ParquetAsync),
        new("Arrow", ".arrow", TypedExport.ArrowAsync),
        new("Avro", ".avro", TypedExport.AvroAsync),
    ];

    /// <summary>Selects a format by file name.</summary>
    /// <param name="path">Destination path.</param>
    /// <returns>The format, or null.</returns>
    internal static ExportFormat? ForPath(string path)
    {
        foreach (var format in All)
        {
            if (path.EndsWith(format.Extension, StringComparison.OrdinalIgnoreCase))
            {
                return format;
            }
        }

        return null;
    }

    /// <summary>Writes a complete file before replacing the destination, so failures and cancellation keep the previous file.</summary>
    /// <param name="rows">Lazy rows.</param>
    /// <param name="path">Destination path.</param>
    /// <param name="cancellationToken">Stops the export.</param>
    /// <returns>Completion of the export.</returns>
    internal async Task SaveAsync(ResultSet rows, string path, CancellationToken cancellationToken)
    {
        const int bufferSize = 64 * 1024;
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, bufferSize, FileOptions.Asynchronous))
            {
                await WriteAsync(rows, stream, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, path, true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
