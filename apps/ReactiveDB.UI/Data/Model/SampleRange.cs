// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Reads the settings of generators.</summary>
internal static class SampleRange
{
    /// <summary>Word between the ends of a range.</summary>
    private const string Separator = " to ";

    /// <summary>Text between the values of a list.</summary>
    private const string Comma = ",";

    /// <summary>Mark around a value that contains a comma.</summary>
    private const char Quote = '"';

    /// <summary>The quotation mark as text.</summary>
    private const string QuoteText = "\"";

    /// <summary>A quotation mark inside a quoted value.</summary>
    private const string TwoQuotes = "\"\"";

    /// <summary>Format of a date.</summary>
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>Writes a range of dates.</summary>
    /// <param name="first">First day.</param>
    /// <param name="last">Last day.</param>
    /// <returns>The setting.</returns>
    internal static string Write(DateOnly first, DateOnly last) =>
        $"{first.ToString(DateFormat, CultureInfo.InvariantCulture)}{Separator}{last.ToString(DateFormat, CultureInfo.InvariantCulture)}";

    /// <summary>Writes a range of numbers.</summary>
    /// <param name="first">Smallest number.</param>
    /// <param name="last">Largest number.</param>
    /// <returns>The setting.</returns>
    internal static string Write(decimal first, decimal last) => $"{first.ToString(CultureInfo.InvariantCulture)}{Separator}{last.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Reads a whole number.</summary>
    /// <param name="column">Column for the message.</param>
    /// <param name="setting">Setting.</param>
    /// <returns>The number.</returns>
    /// <exception cref="InputException">The setting is not a number.</exception>
    internal static long First(string column, string setting) =>
        long.TryParse(setting.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new InputException($"{column}: enter the first number, for example 1.");

    /// <summary>Reads a range of numbers.</summary>
    /// <param name="column">Column for the message.</param>
    /// <param name="setting">Setting.</param>
    /// <returns>Smallest and largest number.</returns>
    /// <exception cref="InputException">The setting is not a range.</exception>
    internal static (decimal First, decimal Last) Numbers(string column, string setting)
    {
        var parts = setting.Split(Separator, StringSplitOptions.TrimEntries);
        return parts.Length == 2
            && decimal.TryParse(parts[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var first)
            && decimal.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var last)
            && first <= last
            ? (first, last)
            : throw new InputException($"{column}: enter the smallest and the largest number, for example 1 to 100.");
    }

    /// <summary>Reads a range of dates.</summary>
    /// <param name="column">Column for the message.</param>
    /// <param name="setting">Setting.</param>
    /// <returns>First and last day.</returns>
    /// <exception cref="InputException">The setting is not a range.</exception>
    internal static (DateOnly First, DateOnly Last) Dates(string column, string setting)
    {
        var parts = setting.Split(Separator, StringSplitOptions.TrimEntries);
        return parts.Length == 2
            && DateOnly.TryParseExact(parts[0], DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var first)
            && DateOnly.TryParseExact(parts[1], DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var last)
            && first <= last
            ? (first, last)
            : throw new InputException($"{column}: enter the first and the last day, for example 2025-01-01 to 2025-12-31.");
    }

    /// <summary>Writes a list of values. Values with a comma or quotation mark are quoted.</summary>
    /// <param name="values">Values.</param>
    /// <returns>The setting.</returns>
    internal static string Join(IReadOnlyList<string> values)
    {
        var parts = new string[values.Count];
        for (var index = 0; index < parts.Length; index++)
        {
            var value = values[index];
            var needsQuotes = value.Contains(Comma, StringComparison.Ordinal) || value.StartsWith(Quote) || value.Trim().Length != value.Length;
            parts[index] = needsQuotes ? $"{Quote}{value.Replace(QuoteText, TwoQuotes, StringComparison.Ordinal)}{Quote}" : value;
        }

        return string.Join(", ", parts);
    }

    /// <summary>Reads a list of values. Quotation marks around a value keep its commas.</summary>
    /// <param name="column">Column for the message.</param>
    /// <param name="setting">Setting.</param>
    /// <returns>At least one value.</returns>
    /// <exception cref="InputException">The list is empty.</exception>
    internal static List<string> Choices(string column, string setting)
    {
        var values = new List<string>();
        var rest = setting.AsSpan().TrimStart();
        while (!rest.IsEmpty)
        {
            var end = rest[0] == Quote ? EndOfQuote(rest) : 0;
            var comma = rest[end..].IndexOf(Comma);
            var last = comma < 0 ? rest.Length : end + comma;
            var value = rest[..last].Trim();
            if (end > 1 && value.Length == end)
            {
                values.Add(value[1..^1].ToString().Replace(TwoQuotes, QuoteText, StringComparison.Ordinal));
            }
            else if (!value.IsEmpty)
            {
                values.Add(value.ToString());
            }

            rest = comma < 0 ? [] : rest[(last + 1)..].TrimStart();
        }

        return values.Count == 0 ? throw new InputException($"{column}: enter the values with commas between them, for example new, paid, sent.") : values;
    }

    /// <summary>Finds the end of a quoted value.</summary>
    /// <param name="text">Text that starts with a quotation mark.</param>
    /// <returns>Position after the closing quotation mark, or zero when there is none.</returns>
    private static int EndOfQuote(ReadOnlySpan<char> text)
    {
        var position = 1;
        while (position < text.Length)
        {
            if (text[position] != Quote)
            {
                position++;
            }
            else if (position + 1 < text.Length && text[position + 1] == Quote)
            {
                position += TwoQuotes.Length;
            }
            else
            {
                return position + 1;
            }
        }

        return 0;
    }
}
