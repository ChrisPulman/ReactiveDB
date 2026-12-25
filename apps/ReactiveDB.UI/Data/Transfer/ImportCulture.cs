// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>A way of writing dates and decimal numbers in text files. It does not depend on the languages installed on the computer.</summary>
/// <param name="Name">Example shown to the user.</param>
/// <param name="Culture">Rules for conversions.</param>
internal sealed record ImportCulture(string Name, CultureInfo Culture)
{
    /// <summary>Digits of a year at the start of an ISO date.</summary>
    private const int YearLength = 4;

    /// <summary>Characters between the parts of a date.</summary>
    private static readonly SearchValues<char> DateSigns = SearchValues.Create("-/.");

    /// <summary>Gets the offered ways. The first one that fits is used. The computer decides whether an unclear date starts with the day or the month.</summary>
    internal static IReadOnlyList<ImportCulture> All { get; } =
    [
        Create("2026-01-31 and 1234.5", "yyyy-MM-dd", "."),
        .. CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern.StartsWith('M') ? (ImportCulture[])[MonthFirst, DayFirst] : [DayFirst, MonthFirst],
        Create("31.01.2026 and 1234,5", "dd.MM.yyyy", ","),
        Create("31/01/2026 and 1234,5", "dd/MM/yyyy", ","),
    ];

    /// <summary>Gets the usual way of most countries with a decimal point.</summary>
    private static ImportCulture DayFirst => Create("31/01/2026 and 1234.5", "dd/MM/yyyy", ".");

    /// <summary>Gets the usual way of the United States.</summary>
    private static ImportCulture MonthFirst => Create("01/31/2026 and 1234.5", "MM/dd/yyyy", ".");

    /// <summary>Gets a value indicating whether a comma stands before the decimals.</summary>
    private bool IsComma => Culture.NumberFormat.NumberDecimalSeparator == ",";

    /// <summary>Selects the way under which most columns are more than text.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>The first way that fits best.</returns>
    internal static ImportCulture Detect(RawRows rows)
    {
        var best = All[0];
        if (!rows.IsText)
        {
            return best;
        }

        var most = 0;
        ColumnFormat[] formats = [];
        foreach (var candidate in All)
        {
            var tried = rows.Formats(candidate.Culture);
            var typed = Count(tried);
            if (typed > most)
            {
                (best, most, formats) = (candidate, typed, tried);
            }

            if (typed == rows.Columns.Count)
            {
                break;
            }
        }

        return HasUnclearComma(rows, best, formats) ? WithComma(rows, most) ?? best : best;
    }

    /// <summary>Reports whether text starts with a date in ISO order or with the separators of a culture. Other dates could be read in the wrong order.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <param name="culture">How dates are written.</param>
    /// <returns>Whether the text can be a date.</returns>
    internal static bool HasDate(string text, CultureInfo culture)
    {
        var first = text.AsSpan().IndexOfAny(DateSigns);
        if (first <= 0 || !char.IsAsciiDigit(text[0]) || (first != YearLength && text[first] != culture.DateTimeFormat.DateSeparator[0]))
        {
            return false;
        }

        var second = text.AsSpan(first + 1).IndexOf(text[first]);
        return second > 0 && int.TryParse(text.AsSpan(first + 1, second), NumberStyles.None, CultureInfo.InvariantCulture, out _);
    }

    /// <summary>Counts the columns that are more than text.</summary>
    /// <param name="formats">Forms of the columns.</param>
    /// <returns>Number of columns.</returns>
    private static int Count(ColumnFormat[] formats)
    {
        var typed = 0;
        foreach (var format in formats)
        {
            typed += format.Kind is ValueKind.Text ? 0 : 1;
        }

        return typed;
    }

    /// <summary>
    /// Reports whether numbers such as 1,234 were read as whole numbers although the comma can be a decimal sign. The character between the fields tells:
    /// countries with a decimal comma write a semicolon. For a tab and other characters, the settings of the computer decide.
    /// </summary>
    /// <param name="rows">Rows.</param>
    /// <param name="way">Way that fits best.</param>
    /// <param name="formats">Forms of the columns with this way.</param>
    /// <returns>Whether a way with a decimal comma is preferred.</returns>
    private static bool HasUnclearComma(RawRows rows, ImportCulture way, ColumnFormat[] formats)
    {
        if (way.IsComma || rows.Delimiter is ',' || (rows.Delimiter is not ';' && CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator != ","))
        {
            return false;
        }

        for (var index = 0; index < formats.Length; index++)
        {
            if (TypeGuess.IsNumeric(formats[index]) && TypeGuess.HasComma(rows.Sample, index))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds a way with a decimal comma that fits as well as another one.</summary>
    /// <param name="rows">Rows.</param>
    /// <param name="typed">Columns that must be more than text.</param>
    /// <returns>The way, or null.</returns>
    private static ImportCulture? WithComma(RawRows rows, int typed)
    {
        foreach (var candidate in All)
        {
            if (candidate.IsComma && Count(rows.Formats(candidate.Culture)) >= typed)
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Creates the rules of one way.</summary>
    /// <param name="name">Example.</param>
    /// <param name="pattern">Date pattern.</param>
    /// <param name="sign">Decimal sign.</param>
    /// <returns>The way.</returns>
    private static ImportCulture Create(string name, string pattern, string sign)
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.DateTimeFormat.DateSeparator = pattern[pattern.AsSpan().IndexOfAny(DateSigns)].ToString();
        culture.DateTimeFormat.ShortDatePattern = pattern;
        culture.NumberFormat.NumberDecimalSeparator = sign;
        culture.NumberFormat.NumberGroupSeparator = sign == "," ? "." : ",";
        return new(name, CultureInfo.ReadOnly(culture));
    }
}
