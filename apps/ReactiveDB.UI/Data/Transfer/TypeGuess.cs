// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Finds the type of a text column from sampled values. Values that would change, such as numbers with leading zeros, stay text.</summary>
internal static class TypeGuess
{
    /// <summary>Digits that a floating-point number keeps.</summary>
    private const int RealDigits = 15;

    /// <summary>Digits that programs write to identify a floating-point number.</summary>
    private const int WrittenDigits = 17;

    /// <summary>Digits of exact numbers that the application handles.</summary>
    private const int ExactDigits = 28;

    /// <summary>Length of a date such as 2026-01-31.</summary>
    private const int DateLength = 10;

    /// <summary>Digits of the year in such a date.</summary>
    private const int YearLength = 4;

    /// <summary>Shortest date, such as 1/2/2026.</summary>
    private const int ShortestDate = 8;

    /// <summary>Length of a UUID.</summary>
    private const int IdentifierLength = 36;

    /// <summary>Words that are clearly flags. Single letters and digits have other meanings too often.</summary>
    private static readonly SearchValues<string> Flags = SearchValues.Create(["true", "false", "yes", "no"], StringComparison.OrdinalIgnoreCase);

    /// <summary>Forms in the order of preference, each with the look that its values need.</summary>
    private static readonly (ColumnFormat Format, Func<string, CultureInfo, bool> Looks)[] Candidates =
    [
        (StoredFormats.Boolean, static (text, _) => Flags.Contains(text)),
        (StoredFormats.Integer, static (text, _) => IsNumber(text, default, ExactDigits)),
        (StoredFormats.Long, static (text, _) => IsNumber(text, default, ExactDigits)),
        (StoredFormats.Real, IsReal),
        (StoredFormats.Number(StoredFormats.MaximumPrecision, StoredFormats.UsualDecimals), static (text, culture) => IsNumber(text, culture.NumberFormat.NumberDecimalSeparator[0], ExactDigits)),
        (StoredFormats.Date, static (text, culture) => text.Length is >= ShortestDate and <= DateLength && ImportCulture.HasDate(text, culture)),
        (StoredFormats.Timestamp, static (text, culture) => text.Length >= ShortestDate && ImportCulture.HasDate(text, culture) && (text.Length <= DateLength || !HasOffset(text))),
        (StoredFormats.Instant, static (text, culture) => text.Length > DateLength && ImportCulture.HasDate(text, culture) && HasOffset(text)),
        (StoredFormats.Time, static (text, culture) => char.IsAsciiDigit(text[0]) && text.Contains(':', StringComparison.Ordinal) && !ImportCulture.HasDate(text, culture)),
        (StoredFormats.Identifier, static (text, _) => text.Length == IdentifierLength),
    ];

    /// <summary>Finds the first form that accepts every sampled value.</summary>
    /// <param name="rows">Sampled rows.</param>
    /// <param name="column">Position of the column.</param>
    /// <param name="culture">How dates and numbers are written.</param>
    /// <returns>Form.</returns>
    internal static ColumnFormat Find(IReadOnlyList<RawRow> rows, int column, CultureInfo culture)
    {
        var candidate = 0;
        var isKnown = false;
        for (var index = 0; index < rows.Count && candidate < Candidates.Length; index++)
        {
            if (Value(rows[index], column) is not { } text)
            {
                continue;
            }

            isKnown = true;
            if (Accepts(candidate, text, culture))
            {
                continue;
            }

            // A later form must also accept the values that were already seen.
            candidate = Next(rows, index, column, candidate + 1, culture);
        }

        return isKnown && candidate < Candidates.Length ? Candidates[candidate].Format : StoredFormats.Text;
    }

    /// <summary>Recognizes dates, times and UUID values in the text of a format that has no types for them.</summary>
    /// <param name="rows">Sampled rows.</param>
    /// <param name="column">Column.</param>
    /// <returns>Form of the values, or text when one of them is not in the form of ISO 8601.</returns>
    internal static ColumnFormat FindDate(IReadOnlyList<RawRow> rows, int column)
    {
        foreach (var row in rows)
        {
            if (Value(row, column) is { } text && text.Length != IdentifierLength && (text.Length < DateLength || text[YearLength] != '-'))
            {
                return StoredFormats.Text;
            }
        }

        var found = Find(rows, column, CultureInfo.InvariantCulture);
        return found.Kind is ValueKind.Date or ValueKind.Timestamp or ValueKind.Instant or ValueKind.Identifier ? found : StoredFormats.Text;
    }

    /// <summary>Reports whether a form holds numbers.</summary>
    /// <param name="format">Form.</param>
    /// <returns>Whether separators between thousands can occur.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsNumeric(ColumnFormat format) => format.Kind is ValueKind.Integer or ValueKind.Number or ValueKind.Real;

    /// <summary>Reports whether a sampled value contains a comma.</summary>
    /// <param name="rows">Sampled rows.</param>
    /// <param name="column">Position of the column.</param>
    /// <returns>Whether one of them does.</returns>
    internal static bool HasComma(IReadOnlyList<RawRow> rows, int column)
    {
        foreach (var row in rows)
        {
            if (Value(row, column) is { } text && text.Contains(',', StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reports whether a floating-point number returns the same digits as an exact one.</summary>
    /// <param name="exact">Exact number.</param>
    /// <returns>Whether no digit changes.</returns>
    internal static bool IsReal(decimal exact)
    {
        var number = double.Parse(exact.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
        return decimal.TryParse(number.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var kept) && kept == exact;
    }

    /// <summary>Finds the next form that accepts the first values.</summary>
    /// <param name="rows">Sampled rows.</param>
    /// <param name="last">Last row that must fit.</param>
    /// <param name="column">Position of the column.</param>
    /// <param name="first">First form to try.</param>
    /// <param name="culture">How dates and numbers are written.</param>
    /// <returns>Position of the form, or the number of forms when none fits.</returns>
    private static int Next(IReadOnlyList<RawRow> rows, int last, int column, int first, CultureInfo culture)
    {
        for (var candidate = first; candidate < Candidates.Length; candidate++)
        {
            var row = last;
            while (row >= 0 && (Value(rows[row], column) is not { } text || Accepts(candidate, text, culture)))
            {
                row--;
            }

            if (row < 0)
            {
                return candidate;
            }
        }

        return Candidates.Length;
    }

    /// <summary>Gets a sampled value that is not missing.</summary>
    /// <param name="row">Row.</param>
    /// <param name="column">Position of the column.</param>
    /// <returns>Trimmed text, or null.</returns>
    private static string? Value(in RawRow row, int column) =>
        row.Problem is null && column < row.Values.Length && row.Values[column] is string text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;

    /// <summary>Reports whether a form keeps a value.</summary>
    /// <param name="candidate">Position of the form.</param>
    /// <param name="text">Value.</param>
    /// <param name="culture">How dates and numbers are written.</param>
    /// <returns>Whether the value fits.</returns>
    private static bool Accepts(int candidate, string text, CultureInfo culture)
    {
        var (format, looks) = Candidates[candidate];
        var plain = IsNumeric(format) && !IsPhone(text, culture) ? GroupedNumber.Simplify(text, culture.NumberFormat) : text;
        return looks(plain, culture) && ValueParser.Parse(plain, format, null, culture).IsValid;
    }

    /// <summary>Recognizes digits between ordinary spaces, which are more often a telephone number or a code than a whole number.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <param name="culture">How numbers are written.</param>
    /// <returns>Whether the text stays as it is.</returns>
    private static bool IsPhone(string text, CultureInfo culture) =>
        text.Contains(' ', StringComparison.Ordinal) && !text.Contains(culture.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal);

    /// <summary>Recognizes numbers that a floating-point column returns with the same digits.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <param name="culture">Culture of the numbers.</param>
    /// <returns>Whether nothing is lost.</returns>
    private static bool IsReal(string text, CultureInfo culture)
    {
        var sign = culture.NumberFormat.NumberDecimalSeparator[0];
        if (IsNumber(text, sign, RealDigits))
        {
            return true;
        }

        return IsNumber(text, sign, WrittenDigits) && decimal.TryParse(text, NumberStyles.Float, culture, out var exact) && IsReal(exact);
    }

    /// <summary>Recognizes numbers without leading zeros and plus signs.</summary>
    /// <param name="text">Value.</param>
    /// <param name="sign">Decimal sign, or the default character for whole numbers.</param>
    /// <param name="limit">Most digits.</param>
    /// <returns>Whether the text is such a number.</returns>
    private static bool IsNumber(string text, char sign, int limit)
    {
        var number = Digits(text.AsSpan(text[0] == '-' ? 1 : 0), sign);
        var end = sign == default ? -1 : number.IndexOf(sign);
        var whole = end < 0 ? number : number[..end];
        var decimals = end < 0 ? default : number[(end + 1)..];
        var hasZeros = whole is ['0', _, ..];
        var count = whole is ['0'] ? decimals.TrimStart('0').Length : whole.Length + decimals.Length;
        return !hasZeros && AreDigits(whole) && AreDigits(decimals) && whole.Length + decimals.Length > 0 && count <= limit;
    }

    /// <summary>Removes an exponent such as E-07. Without a sign it could be part of a code such as 12E3.</summary>
    /// <param name="number">Text after the minus sign.</param>
    /// <param name="sign">Decimal sign, or the default for whole numbers, which have no exponent.</param>
    /// <returns>Digits before the exponent.</returns>
    private static ReadOnlySpan<char> Digits(ReadOnlySpan<char> number, char sign)
    {
        var end = sign == default ? -1 : number.IndexOfAny('e', 'E');
        return end > 0 && number[(end + 1)..] is ['+' or '-', _, ..] exponent && AreDigits(exponent[1..]) ? number[..end] : number;
    }

    /// <summary>Recognizes digits.</summary>
    /// <param name="text">Part of a number.</param>
    /// <returns>Whether there is nothing else.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool AreDigits(ReadOnlySpan<char> text) => text.IndexOfAnyExceptInRange('0', '9') < 0;

    /// <summary>Recognizes a time zone at the end of a time.</summary>
    /// <param name="text">Date with a time.</param>
    /// <returns>Whether there is an offset.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasOffset(string text) => text.EndsWith('Z') || text.AsSpan(DateLength).IndexOfAny('+', '-') >= 0;
}
