// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Encodes immutable scalar variant payloads without losing their CLR type.</summary>
internal static class SqlVariantLeaf
{
    /// <summary>Length of a decimal subtype prefix.</summary>
    private const int PrefixLength = 2;

    /// <summary>Encodes a scalar as invariant storage text.</summary>
    /// <param name="value">The scalar.</param>
    /// <returns>The lossless text.</returns>
    /// <exception cref="FormatException">The scalar type is unsupported.</exception>
    internal static string Encode(object value) => value switch
    {
        decimal number => EncodeDecimal(number),
        ExactDecimal number => $"e:{number}",
        float number => BitConverter.SingleToInt32Bits(number).ToString(CultureInfo.InvariantCulture),
        double number => BitConverter.DoubleToInt64Bits(number).ToString(CultureInfo.InvariantCulture),
        _ => EncodeOther(value),
    };

    /// <summary>Decodes and validates a scalar payload.</summary>
    /// <param name="category">The scalar category.</param>
    /// <param name="text">The encoded payload.</param>
    /// <returns>The typed scalar.</returns>
    /// <exception cref="FormatException">The category or payload is malformed.</exception>
    /// <exception cref="OverflowException">A numeric payload is outside its type range.</exception>
    internal static object Decode(string category, string text)
    {
        var culture = CultureInfo.InvariantCulture;
        return category switch
        {
            "INT8" => sbyte.Parse(text, culture),
            "UINT8" => byte.Parse(text, culture),
            "INT16" => short.Parse(text, culture),
            "UINT16" => ushort.Parse(text, culture),
            "INT32" => int.Parse(text, culture),
            _ => DecodeWide(category, text),
        };
    }

    /// <summary>Decodes wide integers.</summary>
    /// <param name="category">Stored category.</param>
    /// <param name="text">Scalar payload.</param>
    /// <returns>Typed scalar.</returns>
    /// <exception cref="FormatException">The category or payload is invalid.</exception>
    private static object DecodeWide(string category, string text)
    {
        var culture = CultureInfo.InvariantCulture;
        return category switch
        {
            "UINT32" => uint.Parse(text, culture),
            "INT64" => long.Parse(text, culture),
            "UINT64" => ulong.Parse(text, culture),
            "INT128" => Int128.Parse(text, culture),
            "UINT128" => UInt128.Parse(text, culture),
            "BIGNUM" => SqlBigNumber.Cast(text) as BigInteger? ?? throw new FormatException("Invalid or oversized integer payload."),
            _ => DecodeScalar(category, text),
        };
    }

    /// <summary>Decodes real numbers, decimals, strings and booleans.</summary>
    /// <param name="category">Stored category.</param>
    /// <param name="text">Scalar payload.</param>
    /// <returns>Typed scalar.</returns>
    /// <exception cref="FormatException">The category or payload is invalid.</exception>
    private static object DecodeScalar(string category, string text)
    {
        var culture = CultureInfo.InvariantCulture;
        return category switch
        {
            "FLOAT" => BitConverter.Int32BitsToSingle(int.Parse(text, culture)),
            "DOUBLE" => BitConverter.Int64BitsToDouble(long.Parse(text, culture)),
            "DECIMAL" => DecodeDecimal(text),
            "VARCHAR" => text,
            "BOOLEAN" => text switch { "true" => true, "false" => false, _ => throw new FormatException("Invalid boolean payload.") },
            _ => DecodeBinaryOrCalendar(category, text),
        };
    }

    /// <summary>Decodes binary values and calendar components.</summary>
    /// <param name="category">Stored category.</param>
    /// <param name="text">Scalar payload.</param>
    /// <returns>Typed scalar.</returns>
    /// <exception cref="FormatException">The category or payload is invalid.</exception>
    private static object DecodeBinaryOrCalendar(string category, string text)
    {
        var culture = CultureInfo.InvariantCulture;
        return category switch
        {
            "BLOB" => new Blob(Convert.FromBase64String(text)),
            "BIT" => BitString.Parse(text),
            "DATE" => text.StartsWith("e:", StringComparison.Ordinal) ? SqlVariantTemporal.Decode(category, text) : DateOnly.ParseExact(text, "O", culture),
            "TIME" => TimeOnly.ParseExact(text, "O", culture),
            _ => DecodeExtended(category, text),
        };
    }

    /// <summary>Decodes timestamps, intervals and identifiers.</summary>
    /// <param name="category">Stored category.</param>
    /// <param name="text">Scalar payload.</param>
    /// <returns>Typed scalar.</returns>
    /// <exception cref="FormatException">The category or payload is invalid.</exception>
    private static object DecodeExtended(string category, string text)
    {
        var culture = CultureInfo.InvariantCulture;
        return category switch
        {
            "TIMESTAMP" => text.StartsWith("e:", StringComparison.Ordinal) ? SqlVariantTemporal.Decode(category, text) : DateTime.FromBinary(long.Parse(text, culture)),
            "TIMESTAMPTZ" => text.StartsWith("e:", StringComparison.Ordinal) ? SqlVariantTemporal.Decode(category, text) : DateTimeOffset.ParseExact(text, "O", culture),
            "INTERVAL" => TimeSpan.FromTicks(long.Parse(text, culture)),
            "UUID" => Guid.ParseExact(text, "D"),
            _ => SqlVariantTemporal.Decode(category, text),
        };
    }

    /// <summary>Encodes temporal, binary, and integral scalars.</summary>
    /// <param name="value">The scalar.</param>
    /// <returns>The encoded text.</returns>
    /// <exception cref="FormatException">The scalar is unsupported.</exception>
    private static string EncodeOther(object value) => value switch
    {
        SqlExtendedTemporal or NanosecondTimestamp => SqlVariantTemporal.Encode(value),
        DateOnly date => date.ToString("O", CultureInfo.InvariantCulture),
        TimeOnly time => time.ToString("O", CultureInfo.InvariantCulture),
        DateTime timestamp => timestamp.ToBinary().ToString(CultureInfo.InvariantCulture),
        DateTimeOffset timestamp => timestamp.ToString("O", CultureInfo.InvariantCulture),
        TimeSpan interval => interval.Ticks.ToString(CultureInfo.InvariantCulture),
        Guid uuid => uuid.ToString("D"),
        _ => EncodeValue(value),
    };

    /// <summary>Encodes the remaining scalar values.</summary>
    /// <param name="value">Scalar value.</param>
    /// <returns>Encoded payload.</returns>
    /// <exception cref="FormatException">Unsupported scalar type.</exception>
    private static string EncodeValue(object value) => value switch
    {
        Blob blob => Convert.ToBase64String(blob.Bytes),
        BitString bits => bits.ToString(),
        string text => text,
        bool boolean => boolean ? "true" : "false",
        IFormattable when SqlComparison.IsNumber(value) => ((IFormattable)value).ToString(null, CultureInfo.InvariantCulture),
        _ => throw new FormatException("Unsupported variant scalar type."),
    };

    /// <summary>Encodes all four decimal representation words.</summary>
    /// <param name="value">The decimal.</param>
    /// <returns>The tagged bit representation.</returns>
    private static string EncodeDecimal(decimal value)
    {
        var bits = decimal.GetBits(value);
        var parts = new string[bits.Length];
        for (var index = 0; index < bits.Length; index++)
        {
            parts[index] = bits[index].ToString(CultureInfo.InvariantCulture);
        }

        return $"d:{string.Join(":", parts)}";
    }

    /// <summary>Decodes the decimal subtype and its exact representation.</summary>
    /// <param name="text">The tagged decimal payload.</param>
    /// <returns>The CLR decimal or exact decimal.</returns>
    /// <exception cref="FormatException">The tag or representation is invalid.</exception>
    private static object DecodeDecimal(string text)
    {
        if (text.StartsWith("e:", StringComparison.Ordinal))
        {
            return ExactDecimal.Parse(text[PrefixLength..]);
        }

        if (text.StartsWith("d:", StringComparison.Ordinal))
        {
            var parts = text[PrefixLength..].Split(':');
            if (parts.Length == 4)
            {
                try
                {
                    var bits = new int[parts.Length];
                    for (var index = 0; index < parts.Length; index++)
                    {
                        bits[index] = int.Parse(parts[index], CultureInfo.InvariantCulture);
                    }

                    return new decimal(bits);
                }
                catch (ArgumentException exception)
                {
                    throw new FormatException("Invalid decimal representation.", exception);
                }
            }
        }

        throw new FormatException("Invalid decimal subtype or representation.");
    }
}
