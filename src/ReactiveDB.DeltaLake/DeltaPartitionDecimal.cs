// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Validates and parses exact decimal partition values.</summary>
internal static class DeltaPartitionDecimal
{
    /// <summary>Precision guaranteed to fit in a decimal.</summary>
    private const int DecimalMaximumPrecision = 28;

    /// <summary>Maximum supported SQL decimal precision.</summary>
    private const int MaximumPrecision = 38;

    /// <summary>Base used for decimal coefficient scaling.</summary>
    private const int DecimalRadix = 10;

    /// <summary>Validates a supported decimal declaration.</summary>
    /// <param name="type">The decimal type declaration.</param>
    /// <exception cref="NotSupportedException">The declaration is malformed or unsupported.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Validate(string type) => GetDimensions(type);

    /// <summary>Parses a partition value without rounding.</summary>
    /// <param name="type">The decimal type declaration.</param>
    /// <param name="text">The invariant decimal value.</param>
    /// <returns>The exact decimal value.</returns>
    /// <exception cref="NotSupportedException">The declaration is malformed or unsupported.</exception>
    /// <exception cref="FormatException">The value is malformed or exceeds the declared dimensions.</exception>
    internal static object Parse(string type, string text)
    {
        var (precision, scale) = GetDimensions(type);
        var unsigned = Magnitude(text);
        var point = unsigned.IndexOf('.');
        var whole = point < 0 ? unsigned : unsigned[..point];
        var tail = point < 0 ? ReadOnlySpan<char>.Empty : unsigned[(point + 1)..];
        if (!Digits(whole) || (point >= 0 && !Digits(tail)))
        {
            throw new FormatException("Invalid decimal partition value.");
        }

        var integer = whole.TrimStart('0');
        var fraction = tail.TrimEnd('0');
        if (integer.Length > precision - scale || fraction.Length > scale)
        {
            throw new FormatException("Decimal partition value exceeds its declared precision or scale.");
        }

        return precision <= DecimalMaximumPrecision
            ? decimal.Parse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)
            : ParseWide(integer, fraction, scale, text);
    }

    /// <summary>Removes at most one leading sign from a nonempty literal.</summary>
    /// <param name="text">Partition text.</param>
    /// <returns>Unsigned portion.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ReadOnlySpan<char> Magnitude(string text) => text.AsSpan(text[0] is '+' or '-' ? 1 : 0);

    /// <summary>Builds a signed coefficient at the declared scale.</summary>
    /// <param name="integer">Significant whole digits.</param>
    /// <param name="fraction">Fraction without redundant trailing zeros.</param>
    /// <param name="scale">Declared fractional width.</param>
    /// <param name="text">Original signed input.</param>
    /// <returns>Exact partition value.</returns>
    private static ExactDecimal ParseWide(ReadOnlySpan<char> integer, ReadOnlySpan<char> fraction, int scale, string text)
    {
        // At most 38 digits survive validation. No intermediate decimal or string is needed.
        Int128 coefficient = 0;
        foreach (var digit in integer)
        {
            coefficient = (coefficient * DecimalRadix) + (digit - '0');
        }

        foreach (var digit in fraction)
        {
            coefficient = (coefficient * DecimalRadix) + (digit - '0');
        }

        for (var position = fraction.Length; position < scale; position++)
        {
            coefficient *= DecimalRadix;
        }

        return new(text[0] == '-' ? -coefficient : coefficient, scale);
    }

    /// <summary>Checks for one or more decimal digits.</summary>
    /// <param name="value">Candidate digit sequence.</param>
    /// <returns>Whether all characters are ASCII digits.</returns>
    private static bool Digits(ReadOnlySpan<char> value) => !value.IsEmpty && !value.ContainsAnyExceptInRange('0', '9');

    /// <summary>Reads the supported precision and scale.</summary>
    /// <param name="type">The decimal type declaration.</param>
    /// <returns>The precision and scale.</returns>
    /// <exception cref="NotSupportedException">The declaration is malformed or unsupported.</exception>
    private static (int Precision, int Scale) GetDimensions(string type)
    {
        const string prefix = "decimal(";
        var dimensions = type.AsSpan(prefix.Length);
        var comma = dimensions.IndexOf(',');
        if (comma < 1 || !dimensions.EndsWith(")", StringComparison.Ordinal)
            || !int.TryParse(dimensions[..comma], NumberStyles.None, CultureInfo.InvariantCulture, out var precision)
            || !int.TryParse(dimensions[(comma + 1)..^1].TrimStart(' '), NumberStyles.None, CultureInfo.InvariantCulture, out var scale)
            || precision is < 1 or > MaximumPrecision || scale > precision)
        {
            throw new NotSupportedException("Only decimal declarations with precision 1 through 38 and scale 0 through precision are supported.");
        }

        return (precision, scale);
    }
}
