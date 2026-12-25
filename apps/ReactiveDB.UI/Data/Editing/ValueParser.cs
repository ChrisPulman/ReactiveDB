// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Converts text typed by a person to the value that a column stores. Missing values and defaults are chosen elsewhere.</summary>
internal static class ValueParser
{
    /// <summary>Form of a date that every culture understands.</summary>
    private const string DatePattern = "yyyy-MM-dd";

    /// <summary>Words that mean true.</summary>
    private static readonly FrozenSet<string> TrueWords = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, ["true", "t", "yes", "y", "on", "1"]);

    /// <summary>Rules of the types that a value in a column with any type keeps. Numbers and texts have rules of their own.</summary>
    private static readonly FrozenDictionary<Type, ColumnFormat> Types = Array.ConvertAll<(ValueKind Kind, Type Type), ColumnFormat>(
        [
            (ValueKind.Boolean, typeof(bool)),
            (ValueKind.Date, typeof(DateOnly)),
            (ValueKind.Time, typeof(TimeOnly)),
            (ValueKind.Timestamp, typeof(DateTime)),
            (ValueKind.Instant, typeof(DateTimeOffset)),
            (ValueKind.Identifier, typeof(Guid)),
        ],
        static item => new(item.Kind, item.Type)).ToFrozenDictionary(static format => format.Storage);

    /// <summary>Digits of a binary value.</summary>
    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789abcdefABCDEF");

    /// <summary>Words that mean false.</summary>
    private static readonly FrozenSet<string> FalseWords = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, ["false", "f", "no", "n", "off", "0"]);

    /// <summary>Converts text using the culture of the current thread.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="current">Value being replaced, which decides the type in columns that keep any type.</param>
    /// <returns>The typed value, or a message that says what to type.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ParsedValue Parse(string text, ColumnFormat format, object? current = null) => Parse(text, format, current, CultureInfo.CurrentCulture);

    /// <summary>Converts text.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="current">Value being replaced, which decides the type in columns that keep any type.</param>
    /// <param name="culture">Culture of the person who types. ISO dates and a decimal point are accepted in every culture.</param>
    /// <returns>The typed value, or a message that says what to type.</returns>
    internal static ParsedValue Parse(string text, ColumnFormat format, object? current, CultureInfo culture) => format.Kind switch
    {
        ValueKind.Fixed => ParsedValue.Reject("Values of this type cannot be typed here. Change them with SQL."),
        ValueKind.Text => Bounded(text, format),
        ValueKind.Converted => ParsedValue.Accept(text),
        ValueKind.Untyped => format.HasExactTypes ? Variant(text, current, culture) : Untyped(text, current, culture),
        _ when string.IsNullOrWhiteSpace(text) => ParsedValue.Reject("Enter a value, or set the cell to NULL."),
        ValueKind.Date or ValueKind.Time or ValueKind.Timestamp or ValueKind.Instant => ParseTime(text, format, culture),
        ValueKind.Integer or ValueKind.Number or ValueKind.Real => ParseNumber(text, format, culture),
        _ => ParseOther(text, format),
    };

    /// <summary>Converts a date or time.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue ParseTime(string text, ColumnFormat format, CultureInfo culture)
    {
        // SQLite programs also store dates as numbers, for example seconds since 1970.
        var number = format.Storage == typeof(string) ? NumberText.Either(text, CultureInfo.InvariantCulture) : ParsedValue.Reject(string.Empty);
        return format.Kind switch
        {
            _ when number.IsValid => number,
            ValueKind.Date => TimeText.Date(text, format, culture),
            ValueKind.Time => TimeText.Time(text, format, culture),
            ValueKind.Timestamp => TimeText.Timestamp(text, format, culture),
            _ => TimeText.Instant(text, format, culture),
        };
    }

    /// <summary>Converts a number.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue ParseNumber(string text, ColumnFormat format, CultureInfo culture) => format.Kind switch
    {
        ValueKind.Integer => NumberText.Whole(text, format, culture),
        ValueKind.Real => NumberText.Real(text, format, culture),
        _ => format.Storage == typeof(double) ? NumberText.Either(text, culture) : NumberText.Exact(text, format, culture),
    };

    /// <summary>Converts the remaining kinds, which do not depend on the culture.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue ParseOther(string text, ColumnFormat format) => format.Kind switch
    {
        ValueKind.Boolean => Boolean(text.Trim(), format),
        ValueKind.Identifier => Identifier(text.Trim(), format),
        ValueKind.Binary => Binary(text, format),
        ValueKind.Json => NestedText.Check(text),
        ValueKind.Choice => Choice(text.Trim(), format),
        _ => NestedText.Parse(text, format.Storage == typeof(KeyValuePair<object, object?>)),
    };

    /// <summary>Checks the length of text.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Bounded(string text, ColumnFormat format)
    {
        // Sources count characters outside the basic plane once, although a string stores them as two units.
        var length = text.Length;
        if (format.Length != 0 && length > format.Length)
        {
            foreach (var character in text)
            {
                length -= char.IsLowSurrogate(character) ? 1 : 0;
            }
        }

        return format.Length != 0 && length > format.Length
            ? ParsedValue.Reject($"The text has {length:N0} characters. Enter at most {format.Length:N0}.")
            : ParsedValue.Accept(text);
    }

    /// <summary>Converts text for a column that keeps the type of each value.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="current">Value being replaced.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Untyped(string text, object? current, CultureInfo culture)
    {
        if (current is byte[] || (current is null && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)))
        {
            return Binary(text, new(ValueKind.Binary, typeof(byte[])));
        }

        return current is not string && NumberText.Either(text, culture) is { IsValid: true } number ? number : ParsedValue.Accept(text);
    }

    /// <summary>Converts text for a column of SQL Server that keeps the type of each value. A new value has the type that its text looks like.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="current">Value being replaced, whose type stays.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Variant(string text, object? current, CultureInfo culture)
    {
        var known = current is null ? Guess(text) : Types.GetValueOrDefault(current.GetType());
        if (known is not null && Parse(text, known, null, culture) is var parsed && (parsed.IsValid || current is not null))
        {
            return parsed;
        }

        return Exact(text, current, culture) is { } exact ? ParsedValue.Accept(exact) : Untyped(text, current, culture);
    }

    /// <summary>Reads an exact number.</summary>
    /// <param name="text">Typed text.</param>
    /// <param name="current">Value being replaced.</param>
    /// <param name="culture">Culture of the person who types.</param>
    /// <returns>The number, or null when the text or the value to replace is something else. A new number without decimals is a whole number.</returns>
    private static decimal? Exact(string text, object? current, CultureInfo culture)
    {
        var isExact = decimal.TryParse(NumberText.Normalize(text, culture), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number);
        return isExact && (current is decimal || (current is null && number.Scale != 0)) ? number : null;
    }

    /// <summary>Finds the type that a text looks like. Numbers, bytes and other texts are recognized elsewhere.</summary>
    /// <param name="text">Typed text.</param>
    /// <returns>Rules of the type, or null.</returns>
    private static ColumnFormat? Guess(string text)
    {
        if (IsDate(text))
        {
            return Types[text.Length == DatePattern.Length ? typeof(DateOnly) : typeof(DateTime)];
        }

        if (Guid.TryParseExact(text, "D", out _))
        {
            return Types[typeof(Guid)];
        }

        return text is "true" or "false" ? Types[typeof(bool)] : null;
    }

    /// <summary>Reports whether text starts with a date whose year comes first.</summary>
    /// <param name="text">Typed text.</param>
    /// <returns>Whether the separators are at their places.</returns>
    private static bool IsDate(string text) => text.Length >= DatePattern.Length && char.IsAsciiDigit(text[0]) && text[DatePattern.IndexOf('-', StringComparison.Ordinal)] is '-'
        && text[DatePattern.LastIndexOf('-')] is '-';

    /// <summary>Converts a word to true or false.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Boolean(string text, ColumnFormat format)
    {
        var flag = TrueWords.Contains(text);
        if (!flag && !FalseWords.Contains(text))
        {
            return ParsedValue.Reject("Enter true or false.");
        }

        return ParsedValue.Accept(format.Storage == typeof(bool) ? flag : Convert.ToInt64(flag));
    }

    /// <summary>Converts a UUID.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Identifier(string text, ColumnFormat format)
    {
        if (!Guid.TryParse(text, out var id))
        {
            return ParsedValue.Reject("Enter a UUID, such as 123e4567-e89b-12d3-a456-426614174000.");
        }

        return ParsedValue.Accept(format.Storage == typeof(string) ? text : id);
    }

    /// <summary>Converts hexadecimal digits.</summary>
    /// <param name="text">Digits with an optional prefix and spaces.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>The outcome.</returns>
    private static ParsedValue Binary(string text, ColumnFormat format)
    {
        var digits = string.Concat(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || digits.StartsWith("\\x", StringComparison.OrdinalIgnoreCase))
        {
            digits = digits["0x".Length..];
        }

        if (digits.Length % "00".Length != 0 || digits.AsSpan().ContainsAnyExcept(HexDigits))
        {
            return ParsedValue.Reject("Enter pairs of hexadecimal digits, such as 0x4142.");
        }

        var bytes = Convert.FromHexString(digits);
        return format.Length != 0 && bytes.Length > format.Length
            ? ParsedValue.Reject($"The value has {bytes.Length:N0} bytes. Enter at most {format.Length:N0}.")
            : ParsedValue.Accept(bytes);
    }

    /// <summary>Finds a named value, ignoring case.</summary>
    /// <param name="text">Trimmed text.</param>
    /// <param name="format">Column rules.</param>
    /// <returns>The name as it was declared.</returns>
    private static ParsedValue Choice(string text, ColumnFormat format)
    {
        foreach (var choice in format.Choices)
        {
            if (choice.Equals(text, StringComparison.OrdinalIgnoreCase))
            {
                return ParsedValue.Accept(choice);
            }
        }

        return ParsedValue.Reject($"Enter one of these values: {string.Join(", ", format.Choices)}.");
    }
}
