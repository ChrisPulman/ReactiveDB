// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Converts values of any source to the values that a column stores. Nothing is lost silently: a value that does not fit is rejected with a reason.</summary>
internal static class ValueCast
{
    /// <summary>Characters of a date in the form of ISO 8601.</summary>
    private const int DateLength = 10;

    /// <summary>Powers of ten that a decimal holds.</summary>
    private const int DecimalDigits = 28;

    /// <summary>Writes a number without trailing zeros.</summary>
    private const string Plain = "G29";

    /// <summary>Outcome for a missing value.</summary>
    private static readonly ParsedValue Missing = new(null, null);

    /// <summary>Text rules without a limit.</summary>
    private static readonly ColumnFormat AnyText = new(ValueKind.Text, typeof(string));

    /// <summary>Rules under which nested values are written as JSON.</summary>
    private static readonly ColumnFormat AnyNested = new(ValueKind.Nested, typeof(object));

    /// <summary>Powers of ten by exponent.</summary>
    private static readonly decimal[] Powers = CreatePowers();

    /// <summary>Converts one value.</summary>
    /// <param name="value">Value of the source.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <param name="culture">Culture of text values.</param>
    /// <returns>The stored value, or the reason why it does not fit.</returns>
    internal static ParsedValue To(object? value, ColumnFormat format, CultureInfo culture)
    {
        var source = RowShape.Normalize(value);
        if (source is null || (source is string text && IsBlank(text, format)))
        {
            return Missing;
        }

        return source is string words && format.Kind is not ValueKind.Untyped ? ValueParser.Parse(Prepare(words, format, culture), format, null, culture) : FromValue(source, format);
    }

    /// <summary>Writes a value as text without losing the time of a date at midnight.</summary>
    /// <param name="value">Value other than null.</param>
    /// <returns>Text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Text(object value) => ValueText.For(value, value is System.Collections.IEnumerable and not (string or byte[] or Array) ? AnyNested : AnyText);

    /// <summary>Reports whether an exact number fits into a number of digits.</summary>
    /// <param name="number">Number.</param>
    /// <param name="precision">Largest number of digits.</param>
    /// <param name="scale">Largest number of digits after the decimal point.</param>
    /// <returns>Whether it fits without rounding.</returns>
    internal static bool Fits(decimal number, int precision, int scale) =>
        (number.Scale <= scale || decimal.Round(number, Math.Min(scale, DecimalDigits)) == number)
        && (precision - scale > DecimalDigits || Math.Abs(number) < Powers[Math.Max(precision - scale, 0)]);

    /// <summary>Reports whether text stands for a missing value. Only text columns keep an empty text.</summary>
    /// <param name="text">Text.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>Whether nothing is stored.</returns>
    private static bool IsBlank(string text, ColumnFormat format) =>
        format.Kind is not (ValueKind.Text or ValueKind.Converted or ValueKind.Untyped or ValueKind.Choice) && string.IsNullOrWhiteSpace(text);

    /// <summary>Prepares text for its column. Separators between thousands are removed first, because a decimal point is always accepted otherwise.</summary>
    /// <param name="text">Value.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <param name="culture">Culture of text values.</param>
    /// <returns>Text to convert.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Prepare(string text, ColumnFormat format, CultureInfo culture) =>
        TypeGuess.IsNumeric(format) ? GroupedNumber.Simplify(text.Trim(), culture.NumberFormat) : Spaced(text, format);

    /// <summary>Separates the date and the time as SQLite does, because a column that mixes both forms is not sorted by time.</summary>
    /// <param name="text">Value.</param>
    /// <param name="format">Form of the destination.</param>
    /// <returns>Text with a space instead of the letter T.</returns>
    private static string Spaced(string text, ColumnFormat format) =>
        format.Kind is ValueKind.Timestamp && format.Storage == typeof(string) && text.Length > DateLength && text[DateLength] is 'T'
            ? $"{text.AsSpan(0, DateLength)} {text.AsSpan(DateLength + 1)}"
            : text;

    /// <summary>Converts a value that is not text.</summary>
    /// <param name="value">Value.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue FromValue(object value, ColumnFormat format) => format.Kind switch
    {
        ValueKind.Text => ValueParser.Parse(Text(value), format, null, CultureInfo.InvariantCulture),
        ValueKind.Untyped or ValueKind.Fixed => ParsedValue.Accept(value),
        ValueKind.Integer => Whole(value, format),
        ValueKind.Number => Number(value, format),
        ValueKind.Real => Real(value, format),
        ValueKind.Date or ValueKind.Time or ValueKind.Timestamp or ValueKind.Instant => Moment(value, format),
        _ => FromOther(value, format),
    };

    /// <summary>Converts a value for a column that holds neither text nor numbers nor dates.</summary>
    /// <param name="value">Value.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue FromOther(object value, ColumnFormat format) => format.Kind switch
    {
        ValueKind.Boolean when value is bool flag => ParsedValue.Accept(format.Storage == typeof(bool) ? flag : Convert.ToInt64(flag)),
        ValueKind.Boolean when value is double real => ValueParser.Parse(real.ToString(CultureInfo.InvariantCulture), format, null, CultureInfo.InvariantCulture),
        ValueKind.Binary when value is byte[] bytes && (format.Length == 0 || bytes.Length <= format.Length) => ParsedValue.Accept(bytes),
        ValueKind.Identifier when value is Guid id && format.Storage == typeof(Guid) => ParsedValue.Accept(id),
        ValueKind.Json => ParsedValue.Accept(Json(value)),
        ValueKind.Nested when value is System.Collections.IEnumerable and not byte[] => ParsedValue.Accept(value),
        _ => ValueParser.Parse(Text(value), format, null, CultureInfo.InvariantCulture),
    };

    /// <summary>Writes a value as a JSON document.</summary>
    /// <param name="value">Value.</param>
    /// <returns>JSON.</returns>
    private static string Json(object value) => value is bool || CellText.IsNumeric(value) || value is System.Collections.IEnumerable and not (byte[] or Array)
        ? ValueText.For(value, AnyNested)
        : NestedText.Write(new[] { Text(value) })[1..^1];

    /// <summary>Converts to a whole number and refuses fractions.</summary>
    /// <param name="value">Value.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Whole(object value, ColumnFormat format)
    {
        if (ToLong(value) is not { } whole)
        {
            return ValueParser.Parse(value is decimal exact ? exact.ToString(Plain, CultureInfo.InvariantCulture) : Text(value), format, null, CultureInfo.InvariantCulture);
        }

        return format.Storage == typeof(long) ? ParsedValue.Accept(whole) : Narrow(whole, format);
    }

    /// <summary>Gets the whole number that a common type holds.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Number, or null for another type or a fraction.</returns>
    private static long? ToLong(object value) => value switch
    {
        int small => small,
        long large => large,
        bool flag => Convert.ToInt64(flag),
        double real when double.IsInteger(real) && Math.Abs(real) < long.MaxValue => (long)real,
        _ => null,
    };

    /// <summary>Converts a whole number for a column with a smaller range.</summary>
    /// <param name="number">Number.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Narrow(long number, ColumnFormat format) => format.Storage == typeof(int) && number >= format.Minimum && number <= format.Maximum
        ? ParsedValue.Accept((int)number)
        : ValueParser.Parse(number.ToString(CultureInfo.InvariantCulture), format, null, CultureInfo.InvariantCulture);

    /// <summary>Converts to an exact number. Approximate numbers are rounded to the decimals of the column.</summary>
    /// <param name="value">Value.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Number(object value, ColumnFormat format)
    {
        if (format.Storage == typeof(double))
        {
            return value switch
            {
                int or long or double => ParsedValue.Accept(value),
                decimal exact when Shortest((double)exact) != exact => ParsedValue.Reject("The number has more digits than the column keeps. Store it as text."),
                _ => Real(value, format),
            };
        }

        if (ToDecimal(value, format) is not { } known)
        {
            return ValueParser.Parse(Text(value), format, null, CultureInfo.InvariantCulture);
        }

        return format.Precision == 0 || Fits(known, format.Precision, format.Scale)
            ? ParsedValue.Accept(known)
            : ValueParser.Parse(known.ToString(Plain, CultureInfo.InvariantCulture), format, null, CultureInfo.InvariantCulture);
    }

    /// <summary>Gets the exact number that a common type holds.</summary>
    /// <param name="value">Value.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>Number, or null for another type or a number that is too large.</returns>
    private static decimal? ToDecimal(object value, ColumnFormat format) => value switch
    {
        decimal exact => exact,
        int small => small,
        long large => large,
        bool flag => flag ? 1 : 0,
        double or float => Round(Convert.ToDouble(value, CultureInfo.InvariantCulture), format),
        _ => null,
    };

    /// <summary>Converts the digits that identify an approximate number. A cast adds the digits of its binary form on some runtimes.</summary>
    /// <param name="number">Number within the range of a decimal.</param>
    /// <returns>Exact number.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static decimal Shortest(double number) => decimal.Parse(number.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>Rounds an approximate number to the decimals of a column.</summary>
    /// <param name="number">Number.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>The exact number, or null when a decimal cannot hold it.</returns>
    private static decimal? Round(double number, ColumnFormat format)
    {
        if (!double.IsFinite(number) || Math.Abs(number) >= (double)decimal.MaxValue)
        {
            return null;
        }

        var exact = Shortest(number);
        return format.Precision == 0 ? exact : decimal.Round(exact, Math.Min(format.Scale, DecimalDigits));
    }

    /// <summary>Converts to an approximate number.</summary>
    /// <param name="value">Value.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Real(object value, ColumnFormat format) => value switch
    {
        double real => ParsedValue.Accept(format.Storage == typeof(float) ? (float)real : real),
        float real => ParsedValue.Accept(format.Storage == typeof(float) ? real : double.Parse(real.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)),

        // Converting the digits finds the nearest number. A cast can miss it by the last bit.
        decimal exact when format.Storage != typeof(float) => ParsedValue.Accept(double.Parse(exact.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)),
        int or long or decimal or bool => ParsedValue.Accept(format.Storage == typeof(float)
            ? Convert.ToSingle(value, CultureInfo.InvariantCulture)
            : Convert.ToDouble(value, CultureInfo.InvariantCulture)),
        _ => ValueParser.Parse(Text(value), format, null, CultureInfo.InvariantCulture),
    };

    /// <summary>Converts dates and times. A point in time is written in UTC when the column stores no offset.</summary>
    /// <param name="value">Value.</param>
    /// <param name="format">Rules of the destination.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Moment(object value, ColumnFormat format)
    {
        var moment = (value, format.Kind) switch
        {
            (DateTimeOffset instant, not ValueKind.Instant) => instant.UtcDateTime,
            (DateTime day, ValueKind.Date) when TimeOnly.FromDateTime(day) == TimeOnly.MinValue => DateOnly.FromDateTime(day),
            (TimeSpan span, ValueKind.Time) when format.Storage != typeof(TimeSpan) && span >= TimeSpan.Zero && span < TimeSpan.FromDays(1) => TimeOnly.FromTimeSpan(span),
            _ => value,
        };
        return (moment, format.Kind) switch
        {
            (DateOnly, ValueKind.Date) when format.Storage == typeof(DateOnly) => ParsedValue.Accept(moment),
            (TimeOnly, ValueKind.Time) when format.Storage == typeof(TimeOnly) => ParsedValue.Accept(moment),
            (TimeOnly time, ValueKind.Time) when format.Storage == typeof(TimeSpan) => ParsedValue.Accept(time.ToTimeSpan()),
            (TimeSpan span, ValueKind.Time) when format.Storage == typeof(TimeSpan) => ParsedValue.Accept(span),
            (DateTime time, ValueKind.Timestamp) when format.Storage == typeof(DateTime) => ParsedValue.Accept(DateTime.SpecifyKind(time, DateTimeKind.Unspecified)),
            (DateTimeOffset, ValueKind.Instant) when format.Storage == typeof(DateTimeOffset) => ParsedValue.Accept(moment),
            (DateTimeOffset instant, ValueKind.Instant) when format.Storage == typeof(DateTime) => ParsedValue.Accept(instant.UtcDateTime),
            _ => ValueParser.Parse(Text(moment), format, null, CultureInfo.InvariantCulture),
        };
    }

    /// <summary>Computes the powers of ten.</summary>
    /// <returns>Powers by exponent.</returns>
    private static decimal[] CreatePowers()
    {
        const int ten = 10;
        var powers = new decimal[DecimalDigits + 1];
        powers[0] = 1;
        for (var index = 1; index < powers.Length; index++)
        {
            powers[index] = powers[index - 1] * ten;
        }

        return powers;
    }
}
