// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Validates and parses Delta partition scalar values.</summary>
internal static class DeltaPartitionValue
{
    /// <summary>Accepted UTC timestamp formats.</summary>
    private static readonly string[] UtcFormats = ["yyyy-MM-dd'T'HH:mm:ss'Z'", "yyyy-MM-dd'T'HH:mm:ss.FFFFFF'Z'"];

    /// <summary>Accepted unspecified timestamp formats.</summary>
    private static readonly string[] LocalFormats = ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFFFFF"];

    /// <summary>Scalar parsers indexed by Delta type.</summary>
    private static readonly Dictionary<string, Func<string, object>> Parsers = new(StringComparer.Ordinal)
    {
        ["string"] = static text => text,
        ["binary"] = ParseBinary,
        ["integer"] = ParseInteger<int>,
        ["byte"] = ParseInteger<sbyte>,
        ["short"] = ParseInteger<short>,
        ["long"] = ParseInteger<long>,
        ["float"] = ParseReal<float>,
        ["double"] = ParseReal<double>,
        ["boolean"] = static text => ParseBoolean(text),
        ["date"] = static text => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture),
        ["timestamp"] = static text => ParseTimestamp(text),
        ["timestamp_ntz"] = static text => ParseTimestampNtz(text),
    };

    /// <summary>Validates a supported partition type.</summary>
    /// <param name="type">The Delta type declaration.</param>
    /// <exception cref="NotSupportedException">The type is unsupported.</exception>
    internal static void ValidateType(string type)
    {
        if (Parsers.ContainsKey(type))
        {
            return;
        }

        if (type.StartsWith("decimal(", StringComparison.Ordinal))
        {
            DeltaPartitionDecimal.Validate(type);
            return;
        }

        throw new NotSupportedException($"Unsupported Delta partition type '{type}'.");
    }

    /// <summary>Parses a partition value using invariant Delta scalar conventions.</summary>
    /// <param name="type">The validated Delta type declaration.</param>
    /// <param name="text">The partition text; null and empty text represent null.</param>
    /// <returns>The typed value or null.</returns>
    /// <exception cref="NotSupportedException">The type is unsupported.</exception>
    /// <exception cref="FormatException">The value is malformed or outside the type's range.</exception>
    internal static object? Parse(string type, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        return Parsers.TryGetValue(type, out var parser) ? parser(text) : DeltaPartitionDecimal.Parse(type, text);
    }

    /// <summary>Maps each decoded binary partition character to its byte value.</summary>
    /// <param name="text">The decoded partition text.</param>
    /// <returns>The parsed bytes.</returns>
    /// <exception cref="FormatException">A character is outside the byte range.</exception>
    private static byte[] ParseBinary(string text)
    {
        var bytes = new byte[text.Length];
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] > byte.MaxValue)
            {
                throw new FormatException("Invalid binary partition value.");
            }

            bytes[index] = (byte)text[index];
        }

        return bytes;
    }

    /// <summary>Parses an invariant signed integer.</summary>
    /// <typeparam name="T">The integer type.</typeparam>
    /// <param name="text">The partition text.</param>
    /// <returns>The parsed integer.</returns>
    /// <exception cref="FormatException">The partition string is invalid.</exception>
    private static object ParseInteger<T>(string text)
        where T : INumberBase<T>
    {
        if (T.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        throw new FormatException("Invalid integer partition value.");
    }

    /// <summary>Parses a finite invariant floating point value.</summary>
    /// <typeparam name="T">The floating point type.</typeparam>
    /// <param name="text">The partition text.</param>
    /// <returns>The parsed value.</returns>
    /// <exception cref="FormatException">The partition string is invalid.</exception>
    private static object ParseReal<T>(string text)
        where T : INumberBase<T>
    {
        const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
        if (T.TryParse(text, styles, CultureInfo.InvariantCulture, out var value) && T.IsFinite(value))
        {
            return value;
        }

        throw new FormatException("Invalid floating point partition value.");
    }

    /// <summary>Parses a lowercase boolean.</summary>
    /// <param name="text">The partition text.</param>
    /// <returns>The parsed boolean.</returns>
    /// <exception cref="FormatException">Invalid boolean.</exception>
    private static bool ParseBoolean(string text) => text switch
    {
        "true" => true,
        "false" => false,
        _ => throw new FormatException("Invalid boolean partition value."),
    };

    /// <summary>Parses a timestamp preserving its declared time convention.</summary>
    /// <param name="text">The partition text.</param>
    /// <returns>The parsed timestamp.</returns>
    private static DateTime ParseTimestamp(string text)
    {
        var utc = text.EndsWith('Z');
        var timestamp = DateTime.ParseExact(text, utc ? UtcFormats : LocalFormats, CultureInfo.InvariantCulture, DateTimeStyles.None);
        return DateTime.SpecifyKind(timestamp, utc ? DateTimeKind.Utc : DateTimeKind.Unspecified);
    }

    /// <summary>Parses a timestamp without a time zone.</summary>
    /// <param name="text">The partition text.</param>
    /// <returns>The parsed timestamp with an unspecified kind.</returns>
    /// <exception cref="FormatException">The partition string is invalid.</exception>
    private static DateTime ParseTimestampNtz(string text)
    {
        const string Format = "yyyy-MM-dd HH:mm:ss.ffffff";
        const int SecondsLength = 19;
        const int HourOffset = 11;
        const int SecondOffset = 17;
        const int FieldWidth = 2;
        if (text.Length is < SecondsLength or (SecondsLength + 1) || text.Length > Format.Length)
        {
            throw new FormatException("Expected a local timestamp with at most six fractional digits.");
        }

        // Some runtimes normalize end-of-day or leap-second input to a different wall time.
        if (text.AsSpan(HourOffset, FieldWidth).SequenceCompareTo("23") > 0
            || text.AsSpan(SecondOffset, FieldWidth).SequenceCompareTo("59") > 0)
        {
            throw new FormatException("Invalid hour or second in local timestamp.");
        }

        return DateTime.ParseExact(text.AsSpan(), Format.AsSpan(0, text.Length), CultureInfo.InvariantCulture);
    }
}
