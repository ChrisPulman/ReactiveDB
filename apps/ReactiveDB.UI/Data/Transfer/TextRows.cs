// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Reads a delimited text file record by record, so that a damaged record can be named and left out.</summary>
internal static class TextRows
{
    /// <summary>Records between two reports of the position.</summary>
    private const int ReportedRecords = 256;

    /// <summary>Opens a file and reads its first records.</summary>
    /// <param name="path">Path of the file, which can be compressed.</param>
    /// <param name="options">How the text is read.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows whose values are text.</returns>
    internal static async Task<RawRows> OpenAsync(string path, TextOptions options, CancellationToken cancellationToken)
    {
        var names = await NamesAsync(path, options, cancellationToken).ConfigureAwait(false);
        var sample = new List<RawRow>();
        await foreach (var row in ReadAsync(path, options, names.Length, new(), cancellationToken).ConfigureAwait(false))
        {
            sample.Add(row);
            if (sample.Count == RawRows.SampleRows)
            {
                break;
            }
        }

        var columns = Array.ConvertAll(names, static name => new TransferColumn(name, StoredFormats.Text));
        return new(FileCompression.Stem(path), columns, sample, (position, token) => ReadAsync(path, options, names.Length, position, token))
        {
            IsText = true,
            Delimiter = options.Delimiter,
            Bytes = new FileInfo(path).Length,
            Count = sample.Count < RawRows.SampleRows ? sample.Count : null,
        };
    }

    /// <summary>Reads the column names, or numbers the columns of a file without a header.</summary>
    /// <param name="path">Path.</param>
    /// <param name="options">How the text is read.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Different names.</returns>
    private static async Task<string[]> NamesAsync(string path, TextOptions options, CancellationToken cancellationToken)
    {
        using var reader = await StartAsync(path, options, cancellationToken).ConfigureAwait(false);
        var record = await RecordsAsync(reader, path, options, cancellationToken).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false) ?? [];
        var names = new string[record.Length];
        for (var index = 0; index < names.Length; index++)
        {
            names[index] = options.HasHeader && record[index]?.Trim() is { Length: > 0 } name ? name : $"column{index + 1}";
        }

        return UniqueNames.For(names);
    }

    /// <summary>Reads the records after the header.</summary>
    /// <param name="path">Path.</param>
    /// <param name="options">How the text is read.</param>
    /// <param name="width">Number of columns.</param>
    /// <param name="position">Receives the position in the file.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<RawRow> ReadAsync(
        string path,
        TextOptions options,
        int width,
        ReadPosition position,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var reader = await StartAsync(path, options, cancellationToken).ConfigureAwait(false);
        var file = FileCompression.Inner(reader.BaseStream);
        var skips = options.HasHeader;
        long number = 0;
        await foreach (var record in RecordsAsync(reader, path, options, cancellationToken).ConfigureAwait(false))
        {
            if (skips)
            {
                skips = false;
                continue;
            }

            // An empty line between records is not a row.
            if (record is [null or ""] && width > 1)
            {
                continue;
            }

            if (number % ReportedRecords == 0)
            {
                position.MoveTo(file.Position);
            }

            number++;
            yield return Fit(number, record, width);
        }

        position.Complete(file.Position);
    }

    /// <summary>Checks the number of fields.</summary>
    /// <param name="number">Number of the row.</param>
    /// <param name="record">Fields.</param>
    /// <param name="width">Expected fields.</param>
    /// <returns>Row, with a problem when the number differs.</returns>
    private static RawRow Fit(long number, string?[] record, int width)
    {
        var length = record.Length;

        // Programs often write delimiters after the last value.
        while (length > width && string.IsNullOrEmpty(record[length - 1]))
        {
            length--;
        }

        var values = new object?[width];
        Array.Copy(record, values, Math.Min(length, width));
        return new(number, values, length == width ? null : $"The row has {StatusText.Count(length, "field")} instead of {width:N0}.");
    }

    /// <summary>Opens the text and skips the lines before the data.</summary>
    /// <param name="path">Path.</param>
    /// <param name="options">How the text is read.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Reader, which owns the file.</returns>
    private static async Task<StreamReader> StartAsync(string path, TextOptions options, CancellationToken cancellationToken)
    {
        var reader = new StreamReader(FileCompression.Open(path), TextHead.Decoder(options.Encoding), true);
        for (var line = 0; line < options.Skip; line++)
        {
            _ = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        }

        return reader;
    }

    /// <summary>Splits the text into records and explains where that fails.</summary>
    /// <param name="reader">Text.</param>
    /// <param name="path">Path for messages.</param>
    /// <param name="options">How the text is read.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Fields of each record. An unquoted missing value is null.</returns>
    /// <exception cref="InputException">A record is damaged so that the following ones cannot be found.</exception>
    private static async IAsyncEnumerable<string?[]> RecordsAsync(
        StreamReader reader,
        string path,
        TextOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        long number = 0;
        var records = Csv.ReadAsync(reader, new(options.Delimiter, options.Quote, options.NullText), cancellationToken).GetAsyncEnumerator(cancellationToken);
        await using var closing = records.ConfigureAwait(false);
        while (true)
        {
            try
            {
                if (!await records.MoveNextAsync().ConfigureAwait(false))
                {
                    yield break;
                }
            }
            catch (FormatException error)
            {
                throw new InputException($"{Path.GetFileName(path)}: record {number + 1:N0} cannot be read. {error.Message} Check the delimiter and the quote character.");
            }

            number++;
            yield return records.Current;
        }
    }
}
