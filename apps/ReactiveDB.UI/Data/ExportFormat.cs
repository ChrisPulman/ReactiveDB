// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Data;

/// <summary>A file format that can store results.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Extension">File extension including the period.</param>
/// <param name="Settings">Options that the format uses.</param>
/// <param name="WriteAsync">Writes rows to a stream and returns a remark for the user, or null.</param>
internal sealed record ExportFormat(
    string Name,
    string Extension,
    ExportSettings Settings,
    Func<IReadOnlyList<TransferRows>, ExportOptions, Stream, CancellationToken, Task<string?>> WriteAsync)
{
    /// <summary>Options of delimited text.</summary>
    private const ExportSettings Delimited =
        ExportSettings.Delimiter | ExportSettings.Header | ExportSettings.NullText | ExportSettings.Culture | ExportSettings.Compression;

    /// <summary>Gets comma-separated values.</summary>
    internal static ExportFormat Csv { get; } = new("CSV", ".csv", Delimited, TextExport.CsvAsync);

    /// <summary>Gets the supported formats in display order.</summary>
    internal static IReadOnlyList<ExportFormat> All { get; } =
    [
        Csv,
        new("Tab-separated text", ".tsv", Delimited & ~ExportSettings.Delimiter, static (rows, options, stream, token) =>
            TextExport.CsvAsync(rows, options with { Delimiter = '\t' }, stream, token)),
        new("Excel workbook", ".xlsx", ExportSettings.Header | ExportSettings.Table | ExportSettings.SeveralTables, ExcelExport.WriteAsync),
        new("JSON", ".json", ExportSettings.Indentation | ExportSettings.Compression, TextExport.JsonAsync),
        new("JSON Lines", ".jsonl", ExportSettings.Compression, TextExport.JsonLinesAsync),
        new(nameof(Parquet), ".parquet", ExportSettings.Parquet | ExportSettings.Numbers, TypedExport.ParquetAsync),
        new("ORC", ".orc", ExportSettings.Orc | ExportSettings.Numbers, TypedExport.OrcAsync),
        new("Avro", ".avro", ExportSettings.Avro | ExportSettings.Numbers, TypedExport.AvroAsync),
        new("Arrow", ".arrow", ExportSettings.Arrow | ExportSettings.Numbers, TypedExport.ArrowAsync),
        new("SQL script", ".sql", ExportSettings.Script | ExportSettings.SeveralTables | ExportSettings.Compression, SqlExport.WriteAsync),
        new("Markdown table", ".md", ExportSettings.NullText | ExportSettings.Culture, MarkupExport.MarkdownAsync),
        new("Web page", ".html", ExportSettings.NullText | ExportSettings.Culture, MarkupExport.HtmlAsync),
    ];

    /// <summary>Selects a format by file name, ignoring the extension of a compression.</summary>
    /// <param name="path">File name.</param>
    /// <returns>The matching format, or null.</returns>
    internal static ExportFormat? ForPath(string path)
    {
        var extension = Files.FileCompression.DataExtension(path);
        foreach (var format in All)
        {
            if (extension.Equals(format.Extension, StringComparison.OrdinalIgnoreCase))
            {
                return format;
            }
        }

        return null;
    }

    /// <summary>Reports whether the format uses an option.</summary>
    /// <param name="setting">Option.</param>
    /// <returns>Whether it is used.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Uses(ExportSettings setting) => (Settings & setting) != 0;

    /// <summary>Writes a complete file with the usual options before replacing the destination, so failures and cancellation keep the previous file.</summary>
    /// <param name="rows">Rows to write.</param>
    /// <param name="path">Destination path.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Work that completes when the destination is replaced.</returns>
    internal async Task SaveAsync(ResultSet rows, string path, CancellationToken cancellationToken)
    {
        var file = new ExportFile(path, [token => TransferSource.FromStreamAsync("results", rows, token)]);
        _ = await ExportRun.SaveAsync(this, ExportOptions.Default, [file], true, new Progress<State.WorkProgress>(), cancellationToken).ConfigureAwait(false);
    }
}
