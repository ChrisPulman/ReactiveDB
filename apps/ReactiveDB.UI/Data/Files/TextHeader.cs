// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Decides whether the first line of delimited text names the columns.</summary>
internal static class TextHeader
{
    /// <summary>Compares the first line with the lines below it.</summary>
    /// <param name="text">Complete lines.</param>
    /// <param name="options">Delimiter and quote.</param>
    /// <param name="cancellationToken">Stops parsing.</param>
    /// <returns>Whether it differs from them, or holds only text.</returns>
    internal static async Task<bool> ExistsAsync(string text, TextOptions options, CancellationToken cancellationToken)
    {
        var records = await RecordsAsync(text, options, cancellationToken).ConfigureAwait(false);
        var hasValues = false;
        for (var column = 0; records.Count != 0 && column < records[0].Length; column++)
        {
            var isValue = IsValue(records[0][column]);
            var hasValuesBelow = HasValuesBelow(records, column);
            if (!isValue && hasValuesBelow)
            {
                return true;
            }

            hasValues |= isValue && (records.Count == 1 || hasValuesBelow);
        }

        return !hasValues;
    }

    /// <summary>Splits the first lines into fields.</summary>
    /// <param name="text">Complete lines.</param>
    /// <param name="options">Delimiter and quote.</param>
    /// <param name="cancellationToken">Stops parsing.</param>
    /// <returns>Fields of each line.</returns>
    private static async Task<List<string?[]>> RecordsAsync(string text, TextOptions options, CancellationToken cancellationToken)
    {
        var records = new List<string?[]>();
        using var reader = new StringReader(text);
        try
        {
            await foreach (var record in Csv.ReadAsync(reader, TextHead.Csv(options), cancellationToken).Take(TextHead.Lines).ConfigureAwait(false))
            {
                records.Add(record);
            }
        }
        catch (FormatException)
        {
            // The lines before the damaged one are enough.
        }

        return records;
    }

    /// <summary>Reports whether a column holds only numbers and dates below the first line.</summary>
    /// <param name="records">First lines.</param>
    /// <param name="column">Column ordinal.</param>
    /// <returns>Whether at least one was found and nothing else.</returns>
    private static bool HasValuesBelow(List<string?[]> records, int column)
    {
        var found = false;
        for (var index = 1; index < records.Count; index++)
        {
            var text = column < records[index].Length ? records[index][column] : null;
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            if (!IsValue(text))
            {
                return false;
            }

            found = true;
        }

        return found;
    }

    /// <summary>Recognizes numbers and dates, which rarely name a column.</summary>
    /// <param name="text">Field.</param>
    /// <returns>Whether it is a value.</returns>
    private static bool IsValue(string? text) =>
        double.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _)
        || DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
}
