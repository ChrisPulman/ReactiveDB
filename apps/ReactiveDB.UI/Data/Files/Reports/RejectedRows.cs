// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Finds the records of a text file that do not fit its columns.</summary>
/// <param name="Count">Number of rejected records.</param>
/// <param name="Rows">The first ones.</param>
internal sealed record RejectedRows(long Count, List<RejectedRow> Rows)
{
    /// <summary>Most records that are kept.</summary>
    internal const int Maximum = 1000;

    /// <summary>Number of rows between two reports of the progress.</summary>
    private const int ProgressRows = 100_000;

    /// <summary>Reads the file twice: once to find the records, and once to get their text.</summary>
    /// <param name="text">File with its options.</param>
    /// <param name="progress">Receives the number of rows.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Rejected records.</returns>
    internal static async Task<RejectedRows> ReadAsync(TextFile text, IProgress<string> progress, CancellationToken cancellationToken)
    {
        var rejects = new List<CsvReject>();
        var (count, read) = (0L, 0L);

        // Types that come from the whole file fit every value, so only the number of fields can be wrong.
        var options = text.Options with { IgnoreBadRows = true, AllText = text.Options.AllText || text.Options.ReadsAllForTypes };
        await foreach (var _ in TextStream.ReadAsync(text.File, options, Add, cancellationToken).ConfigureAwait(false))
        {
            // Only the number of rows is wanted beside the rejected records.
            read++;
            if (read % ProgressRows == 0)
            {
                progress.Report($"{StatusText.Rows(read)} read, {StatusText.Count(count, "line")} rejected");
            }
        }

        return new(count, rejects.Count == 0 ? [] : await TextsAsync(text, rejects, cancellationToken).ConfigureAwait(false));

        void Add(CsvReject reject)
        {
            count++;
            if (rejects.Count < Maximum)
            {
                rejects.Add(reject);
            }
        }
    }

    /// <summary>Reads the text of rejected records.</summary>
    /// <param name="text">File with its options.</param>
    /// <param name="rejects">Records in file order.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Records with their text.</returns>
    private static async Task<List<RejectedRow>> TextsAsync(TextFile text, List<CsvReject> rejects, CancellationToken cancellationToken)
    {
        var rows = new List<RejectedRow>(rejects.Count);
        using var reader = await TextStream.OpenAsync(text.File, text.Options, cancellationToken).ConfigureAwait(false);
        var number = 0L;
        await foreach (var record in Csv.ReadAsync(reader, TextHead.Csv(text.Options), cancellationToken).ConfigureAwait(false))
        {
            number++;
            while (rows.Count < rejects.Count && rejects[rows.Count] is var reject && reject.RecordNumber == number)
            {
                var value = reject.FieldNumber > 0 && reject.FieldNumber <= record.Length ? record[reject.FieldNumber - 1] : null;
                rows.Add(new(number, reject.FieldNumber, Reason(reject, record.Length, value), string.Join(text.Options.Delimiter, record)));
            }

            if (rows.Count == rejects.Count)
            {
                break;
            }
        }

        return rows;
    }

    /// <summary>Explains a problem.</summary>
    /// <param name="reject">Rejected record.</param>
    /// <param name="fields">Number of its fields.</param>
    /// <param name="value">Value of the field, or null.</param>
    /// <returns>The explanation.</returns>
    private static string Reason(CsvReject reject, int fields, string? value) => reject.Reason switch
    {
        CsvRejectReason.TooFewFields => string.Create(CultureInfo.CurrentCulture, $"Only {StatusText.Count(fields, "field")}"),
        CsvRejectReason.TooManyFields => string.Create(CultureInfo.CurrentCulture, $"{StatusText.Count(fields, "field")}, which are too many"),
        _ => $"'{CellText.Preview(value)}' has the wrong type",
    };
}
