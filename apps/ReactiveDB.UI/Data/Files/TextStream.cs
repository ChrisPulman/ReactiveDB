// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Reads delimited text that SQL file functions cannot read in place, because of its encoding or compression.</summary>
internal static class TextStream
{
    /// <summary>Reads every row.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="options">How the text is read.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows with detected types.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(string path, TextOptions options, CancellationToken cancellationToken) =>
        ReadAsync(path, options, static _ => { }, cancellationToken);

    /// <summary>Reads the rows and reports the ones that are left out.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="options">How the text is read.</param>
    /// <param name="rejected">Receives the records that do not fit the columns.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rows with detected types.</returns>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        string path,
        TextOptions options,
        Action<CsvReject> rejected,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Lines are skipped before the text reaches the query. Every other option is written, so that nothing is detected again.
        var arguments = (options with { Skip = 0, AllText = false, ReadsAllForTypes = false }).Arguments(new() { Delimiter = default, HasHeader = !options.HasHeader });
        if (options is { AllText: true, Columns.Count: 0 })
        {
            arguments += await ColumnsAsync(path, options, cancellationToken).ConfigureAwait(false);
        }

        using var reader = await OpenAsync(path, options, cancellationToken).ConfigureAwait(false);
        await foreach (var row in reader.QueryCsvWithRejectsAsync($"SELECT * FROM read_csv_auto('input'{arguments})", rejected, cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Opens the text and skips its first lines.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="options">Encoding and lines to skip.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The owned reader.</returns>
    internal static async ValueTask<StreamReader> OpenAsync(string path, TextOptions options, CancellationToken cancellationToken)
    {
        var reader = new StreamReader(FileCompression.Open(path), TextHead.Decoder(options.Encoding), true);
        for (var line = 0; line < options.Skip; line++)
        {
            _ = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        }

        return reader;
    }

    /// <summary>Declares every column as text.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="options">How the text is read.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The argument that declares the columns, or empty text for an empty file.</returns>
    private static async ValueTask<string> ColumnsAsync(string path, TextOptions options, CancellationToken cancellationToken)
    {
        using var reader = await OpenAsync(path, options, cancellationToken).ConfigureAwait(false);
        var first = await Csv.ReadAsync(reader, TextHead.Csv(options), cancellationToken).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (first is null)
        {
            return string.Empty;
        }

        var columns = new TextColumn[first.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = new(options.HasHeader ? first[index] ?? string.Empty : $"column{index}", "VARCHAR");
        }

        return $", columns = {TextOptions.ColumnMap(columns)}";
    }
}
