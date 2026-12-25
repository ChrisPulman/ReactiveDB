// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Writes values as text in the form that the user chose for an export.</summary>
/// <param name="options">Options of the file.</param>
internal sealed class TextCells(ExportOptions options)
{
    /// <summary>Pattern of a date without a time, or an empty string for ISO dates.</summary>
    private readonly string _date = DatePart(options.TimePattern);

    /// <summary>Formats a value in a neutral form. A time at midnight is written too, so that every value of a column has the same form.</summary>
    /// <param name="value">Value that is not null.</param>
    /// <returns>Text.</returns>
    internal static string Plain(object value) => value is DateTime time ? time.ToString(TimeText.TimestampPattern, CultureInfo.InvariantCulture) : CellText.Format(value);

    /// <summary>Formats a value.</summary>
    /// <param name="value">Value other than null.</param>
    /// <returns>Text.</returns>
    internal string Format(object value)
    {
        var plain = RowShape.Normalize(value)!;
        if (options.TimePattern.Length != 0)
        {
            switch (plain)
            {
                case DateOnly date:
                {
                    return _date.Length == 0 ? CellText.Format(date) : date.ToString(_date, CultureInfo.InvariantCulture);
                }

                case DateTime time:
                {
                    return time.ToString(options.TimePattern, CultureInfo.InvariantCulture);
                }

                case DateTimeOffset instant:
                {
                    return instant.ToString($"{options.TimePattern} zzz", CultureInfo.InvariantCulture);
                }
            }
        }

        var text = Plain(plain);
        return options.DecimalSign != '.' && CellText.IsNumeric(plain) ? text.Replace('.', options.DecimalSign) : text;
    }

    /// <summary>Takes the date from a pattern of dates and times.</summary>
    /// <param name="pattern">Pattern.</param>
    /// <returns>The part before the first hour.</returns>
    private static string DatePart(string pattern)
    {
        var hour = pattern.AsSpan().IndexOfAny('H', 'h');
        return (hour < 0 ? pattern : pattern[..hour]).TrimEnd(' ', 'T', ',', '\'');
    }
}
