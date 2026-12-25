// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Describes an Arrow file or stream.</summary>
internal static class ArrowReport
{
    /// <summary>Rows that are examined to find the type of a column.</summary>
    private const int ExaminedRows = 1000;

    /// <summary>Reads the first batch.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Overview, columns and batches.</returns>
    internal static async Task<FileReport> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        var isFile = await FileRows.IsArrowFileAsync(stream, cancellationToken).ConfigureAwait(false);
        var facts = FileReports.File(path, isFile ? "Arrow file" : "Arrow stream");
        await using var batches = BatchesAsync(stream, isFile, path, cancellationToken).GetAsyncEnumerator(cancellationToken);
        var columns = Columns(await batches.MoveNextAsync().ConfigureAwait(false) ? batches.Current : null);
        facts.Add(("Number of columns", (long)columns.Rows.Length));
        return new(facts, [columns, FileList.Later("Batches", (progress, token) => CountAsync(path, progress, token))]);
    }

    /// <summary>Reads batches of either format.</summary>
    /// <param name="stream">File.</param>
    /// <param name="isFile">Whether the file has a footer.</param>
    /// <param name="path">Full path, whose limits apply.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Batches.</returns>
    private static IAsyncEnumerable<ArrowManagedBatch> BatchesAsync(Stream stream, bool isFile, string path, CancellationToken cancellationToken)
    {
        var limits = FileLimits.Arrow(path);
        var batches = isFile ? ArrowIpc.ReadFileBatchesAsync(stream, limits, cancellationToken) : ArrowIpc.ReadBatchesAsync(stream, limits, cancellationToken);
        return FileLimits.GuardAsync(batches, path, cancellationToken);
    }

    /// <summary>Lists the columns of a batch.</summary>
    /// <param name="batch">First batch, or null for an empty file.</param>
    /// <returns>The list.</returns>
    private static FileList Columns(ArrowManagedBatch? batch)
    {
        var rows = new object?[batch?.ColumnCount ?? 0][];
        for (var column = 0; column < rows.Length; column++)
        {
            object? value = null;
            for (var row = 0; value is null && row < Math.Min(batch!.Length, ExaminedRows); row++)
            {
                value = batch.GetValue(row, column);
            }

            rows[column] = [batch!.GetName(column), value is null ? "Only missing values" : FileTableCatalog.SqlType(value.GetType().Name)];
        }

        return new("Columns", ["Column", "Type of the values"], rows) { Note = $"The types come from the first {ExaminedRows:N0} rows." };
    }

    /// <summary>Reads the whole file to count the rows of every batch.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="progress">Receives the number of batches.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The list.</returns>
    private static async Task<FileList> CountAsync(string path, IProgress<string> progress, CancellationToken cancellationToken)
    {
        const long step = 100_000;
        await using var stream = TableFiles.OpenShared(path);
        var isFile = await FileRows.IsArrowFileAsync(stream, cancellationToken).ConfigureAwait(false);
        var rows = new List<object?[]>();
        var (count, total) = (0L, 0L);
        await foreach (var batch in BatchesAsync(stream, isFile, path, cancellationToken).ConfigureAwait(false))
        {
            if (rows.Count < FileList.MaximumRows)
            {
                rows.Add([count, (long)batch.Length, total]);
            }

            count++;
            total += batch.Length;
            if (total / step != (total - batch.Length) / step)
            {
                progress.Report($"{StatusText.Rows(total)} in {Batches(count)}");
            }
        }

        var note = $"{StatusText.Rows(total)} in {Batches(count)}. {FileList.Limit(count, "entry")}";
        return new("Batches", ["Batch", "Rows", "First row"], [.. rows]) { Note = note };
    }

    /// <summary>Counts batches.</summary>
    /// <param name="count">Number of batches.</param>
    /// <returns>Text with the matching singular or plural.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Batches(long count) => count == 1 ? "1 batch" : $"{count:N0} batches";
}
