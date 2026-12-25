// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Reads numbers as people type them. A point is always accepted as the decimal separator, because results are shown that way.</summary>
internal static class NumberText
{
    /// <summary>Significant digits that a decimal always keeps.</summary>
    private const int ExactDigits = 28;

    /// <summary>Message about a number beyond the range of a column.</summary>
    private const string TooLarge = "The number is too large for this column.";

    /// <summary>Number shown in messages.</summary>
    private const double Example = 1234.5;

    /// <summary>Digits in a group when a culture names no size.</summary>
    private const int DefaultGroup = 3;

    /// <summary>Reads a whole number.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The value in the storage type of the column.</returns>
    internal static ParsedValue Whole(string text, ColumnFormat format, CultureInfo culture)
    {
        // A point can only separate groups when what follows is not zero, as in the German form of one thousand.
        return (TryWhole(Normalize(text, culture), out var number) || TryWhole(Ungroup(text.Trim(), culture.NumberFormat), out number))
            && number >= format.Minimum && number <= format.Maximum
            ? ParsedValue.Accept(Store(number, format.Storage))
            : ParsedValue.Reject($"Enter a whole number from {format.Minimum.ToString("N0", culture)} to {format.Maximum.ToString("N0", culture)}.");
    }

    /// <summary>Reads an exact number.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>A decimal, or text with every digit when a decimal would round it.</returns>
    internal static ParsedValue Exact(string text, ColumnFormat format, CultureInfo culture)
    {
        if (Normalize(text, culture) is not { } invariant || !invariant.AsSpan().ContainsAnyInRange('0', '9'))
        {
            return NotNumber(culture);
        }

        // Columns can hold more digits than a decimal. Such a number stays text, which every source reads exactly.
        var isDecimal = decimal.TryParse(invariant, NumberStyles.Float, CultureInfo.InvariantCulture, out var number);
        var hasExponent = invariant.Contains('e', StringComparison.OrdinalIgnoreCase);
        if (!isDecimal && hasExponent)
        {
            return ParsedValue.Reject(TooLarge);
        }

        var written = hasExponent ? number.ToString(CultureInfo.InvariantCulture) : invariant.TrimStart('+');
        var (whole, decimals) = Measure(written);
        return format.Precision != 0 && Excess(whole, decimals, format) is { } error
            ? ParsedValue.Reject(error)
            : ParsedValue.Accept(whole + decimals > ExactDigits ? written : number);
    }

    /// <summary>Reads a binary floating point number.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The value in the storage type of the column.</returns>
    internal static ParsedValue Real(string text, ColumnFormat format, CultureInfo culture)
    {
        if (!double.TryParse(Normalize(text, culture) ?? text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return NotNumber(culture);
        }

        if (format.Storage != typeof(float))
        {
            return ParsedValue.Accept(number);
        }

        var single = float.Parse(Normalize(text, culture) ?? text, NumberStyles.Float, CultureInfo.InvariantCulture);
        return float.IsFinite(single) || !double.IsFinite(number) ? ParsedValue.Accept(single) : ParsedValue.Reject(TooLarge);
    }

    /// <summary>Reads a number for a column that keeps integers and real numbers.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>An integer when nothing is lost, otherwise a real number.</returns>
    internal static ParsedValue Either(string text, CultureInfo culture)
    {
        var invariant = Normalize(text, culture);
        if (long.TryParse(invariant, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole))
        {
            return ParsedValue.Accept(whole);
        }

        return double.TryParse(invariant, NumberStyles.Float, CultureInfo.InvariantCulture, out var real) ? ParsedValue.Accept(real) : NotNumber(culture);
    }

    /// <summary>Rewrites a number with a point as its decimal separator and without group separators.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The rewritten number, or null when the text is not a number in this culture or in the invariant form.</returns>
    internal static string? Normalize(string text, CultureInfo culture)
    {
        var trimmed = text.Trim();
        return double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out _)
            ? trimmed
            : Ungroup(trimmed, culture.NumberFormat) ?? Ungroup(trimmed, CultureInfo.InvariantCulture.NumberFormat);
    }

    /// <summary>Reads a whole number, which a spreadsheet can write with decimals that are all zero.</summary>
    /// <param name="invariant">Number with a point as its decimal separator, or null.</param>
    /// <param name="number">Whole number.</param>
    /// <returns>Whether nothing was lost.</returns>
    private static bool TryWhole(string? invariant, out BigInteger number)
    {
        var point = invariant?.IndexOf('.', StringComparison.Ordinal) ?? -1;
        var digits = point >= 0 && invariant.AsSpan(point + 1).Trim('0').IsEmpty ? invariant![..point] : invariant;
        return BigInteger.TryParse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>Counts the digits that carry a value.</summary>
    /// <param name="number">Invariant number without an exponent.</param>
    /// <returns>Digits before and after the decimal point.</returns>
    private static (int Whole, int Decimals) Measure(string number)
    {
        var point = number.IndexOf('.', StringComparison.Ordinal);
        var whole = point < 0 ? number : number[..point];
        return (whole.TrimStart('-').TrimStart('0').Length, point < 0 ? 0 : number[(point + 1)..].TrimEnd('0').Length);
    }

    /// <summary>Explains why a number does not fit the declared precision, because sources round or reject it differently.</summary>
    /// <param name="whole">Digits before the decimal point.</param>
    /// <param name="decimals">Digits after the decimal point.</param>
    /// <param name="format">Column rules with a precision.</param>
    /// <returns>What to type instead, or null when the number fits.</returns>
    private static string? Excess(int whole, int decimals, ColumnFormat format)
    {
        if (whole > format.Precision - format.Scale)
        {
            return $"The number is too large. Enter at most {Digits(format.Precision - format.Scale)} before the decimal separator.";
        }

        if (decimals <= format.Scale)
        {
            return null;
        }

        return format.Scale == 0 ? "Enter a number without decimals." : $"Enter at most {Digits(format.Scale)} after the decimal separator.";
    }

    /// <summary>Rewrites a number written in a culture, rejecting separators in unusual positions, so that "1,5" never becomes fifteen.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Separators.</param>
    /// <returns>The rewritten number, or null.</returns>
    private static string? Ungroup(string text, NumberFormatInfo format)
    {
        var separator = format.NumberGroupSeparator;
        var normalized = text.Replace(format.NegativeSign, "-", StringComparison.Ordinal);
        if (string.IsNullOrWhiteSpace(separator) || separator is "’")
        {
            // Keyboards produce an ordinary space or apostrophe instead of the typographic character.
            normalized = normalized.Replace(separator, "_", StringComparison.Ordinal).Replace('\u00a0', '_').Replace('\u202f', '_').Replace(' ', '_').Replace('\'', '_');
            separator = "_";
        }

        var point = normalized.IndexOf(format.NumberDecimalSeparator, StringComparison.Ordinal);
        var whole = point < 0 ? normalized : normalized[..point];
        var rest = point < 0 ? string.Empty : $".{normalized[(point + format.NumberDecimalSeparator.Length)..]}";
        var groups = whole.TrimStart('-', '+').Split(separator);
        if (!AreRegular(groups, format.NumberGroupSizes))
        {
            return null;
        }

        var result = $"{(whole.StartsWith('-') ? "-" : string.Empty)}{string.Concat(groups)}{rest}";
        return double.TryParse(result, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? result : null;
    }

    /// <summary>Checks the sizes of digit groups from right to left.</summary>
    /// <param name="groups">Groups of digits from left to right.</param>
    /// <param name="sizes">Group sizes of the culture, where the last one repeats.</param>
    /// <returns>Whether every separator is in its usual position.</returns>
    private static bool AreRegular(string[] groups, int[] sizes)
    {
        for (var index = groups.Length - 1; index > 0; index--)
        {
            var size = sizes.Length == 0 ? DefaultGroup : sizes[Math.Min(groups.Length - 1 - index, sizes.Length - 1)];
            if (groups[index].Length != size)
            {
                return false;
            }
        }

        return groups.Length == 1 || groups[0].Length != 0;
    }

    /// <summary>Converts a whole number to a CLR type that holds it.</summary>
    /// <param name="number">Value within the range of the type.</param>
    /// <param name="type">Storage type.</param>
    /// <returns>The boxed value.</returns>
    private static object Store(BigInteger number, Type type)
    {
        if (type == typeof(Int128))
        {
            return (Int128)number;
        }

        return type == typeof(UInt128)
            ? (UInt128)number
            : ((IConvertible)(decimal)number).ToType(type, CultureInfo.InvariantCulture);
    }

    /// <summary>Counts digits in words.</summary>
    /// <param name="count">Number of digits.</param>
    /// <returns>Text such as "1 digit".</returns>
    private static string Digits(int count) => count == 1 ? "1 digit" : $"{count:N0} digits";

    /// <summary>Rejects text that is not a number.</summary>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The rejection.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ParsedValue NotNumber(CultureInfo culture) => ParsedValue.Reject($"Enter a number, such as {Example.ToString(culture)}.");
}
