// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Reads flat Parquet tables from caller-owned streams.</summary>
public static partial class Parquet
{
    /// <summary>Decimal converted and logical annotation identifier.</summary>
    private const int DecimalAnnotation = 5;

    /// <summary>Decimal scale metadata identifier.</summary>
    private const int DecimalScaleField = 7;

    /// <summary>Decimal precision metadata identifier.</summary>
    private const int DecimalPrecisionField = 8;

    /// <summary>Converts decimal physical integers without rounding.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="physical">Physical type.</param>
    /// <param name="values">Decoded values.</param>
    /// <returns>Whether a decimal annotation was present.</returns>
    /// <exception cref="ArgumentNullException">An input is null.</exception>
    /// <exception cref="FormatException">The annotation or value is invalid.</exception>
    internal static bool ReadDecimal(Dictionary<int, object> field, long physical, object?[] values)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(values);
        var legacy = field.ContainsKey(ReadValue6) && ReadNumber(field, ReadValue6) == DecimalAnnotation;
        var logical = field.TryGetValue(ReadLogicalTypeField, out var raw) ? ReadStruct(raw) : null;
        if (!legacy && (logical is null || !logical.ContainsKey(DecimalAnnotation)))
        {
            return false;
        }

        var (scale, precision) = ReadDecimalParameters(field, logical);
        ReadDecimalValidate(field, physical, legacy, scale, precision);
        const int radix = 10;
        var precisionLimit = BigInteger.Pow(radix, (int)precision);
        for (var index = 0; index < values.Length; index++)
        {
            if (values[index] is { } value)
            {
                values[index] = ReadDecimalValue(ReadDecimalInteger(value, physical), scale, precisionLimit);
            }
        }

        return true;
    }

    /// <summary>Reads matching legacy and logical decimal parameters.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="logical">Logical union.</param>
    /// <returns>Scale and precision.</returns>
    /// <exception cref="FormatException">The annotations conflict.</exception>
    private static (long Scale, long Precision) ReadDecimalParameters(Dictionary<int, object> field, Dictionary<int, object>? logical)
    {
        var scale = field.ContainsKey(DecimalScaleField) ? ReadNumber(field, DecimalScaleField) : 0;
        var precision = field.ContainsKey(DecimalPrecisionField) ? ReadNumber(field, DecimalPrecisionField) : 0;
        if (logical is null)
        {
            return (scale, precision);
        }

        if (logical.Count != 1 || !logical.TryGetValue(DecimalAnnotation, out var payload))
        {
            throw new FormatException("Conflicting decimal annotations.");
        }

        var annotation = ReadStruct(payload);
        var logicalScale = ReadNumber(annotation, 1);
        var logicalPrecision = ReadNumber(annotation, ReadValue2);
        ReadDecimalMatchingParameter(field, DecimalScaleField, logicalScale);
        ReadDecimalMatchingParameter(field, DecimalPrecisionField, logicalPrecision);
        return (logicalScale, logicalPrecision);
    }

    /// <summary>Checks duplicate parameter agreement.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="key">Parameter identifier.</param>
    /// <param name="value">Logical parameter.</param>
    /// <exception cref="FormatException">The parameters conflict.</exception>
    private static void ReadDecimalMatchingParameter(Dictionary<int, object> field, int key, long value)
    {
        if (field.ContainsKey(key) && ReadNumber(field, key) != value)
        {
            throw new FormatException("Conflicting decimal parameters.");
        }
    }

    /// <summary>Validates decimal parameter ranges and physical capacity.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="physical">Physical type.</param>
    /// <param name="legacy">Whether a legacy decimal exists.</param>
    /// <param name="scale">Scale.</param>
    /// <param name="precision">Precision.</param>
    /// <exception cref="FormatException">The annotation is invalid.</exception>
    private static void ReadDecimalValidate(Dictionary<int, object> field, long physical, bool legacy, long scale, long precision)
    {
        const int maximumPrecision = 38;
        if ((field.ContainsKey(ReadValue6) && !legacy) || precision is <= 0 or > maximumPrecision || scale < 0 || scale > precision)
        {
            throw new FormatException("Invalid decimal annotation.");
        }

        var capacity = ReadDecimalCapacity(field, physical);
        if (precision > capacity)
        {
            throw new FormatException("Invalid decimal precision.");
        }
    }

    /// <summary>Determines physical decimal precision capacity.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="physical">Physical type.</param>
    /// <returns>Maximum precision.</returns>
    /// <exception cref="FormatException">The physical type is invalid.</exception>
    private static long ReadDecimalCapacity(Dictionary<int, object> field, long physical)
    {
        const int intPrecision = 9;
        const int longPrecision = 18;
        switch (physical)
        {
            case 1:
                return intPrecision;
            case ReadValue2:
                return longPrecision;
            case ReadValue6:
                return int.MaxValue;
            case ReadValue7:
            {
                var width = ReadNumber(field, ReadValue2);
                if (width is <= 0 or > ReadMaximumChunkBytes)
                {
                    throw new FormatException("Invalid fixed decimal width.");
                }

                return (long)Math.Floor(((width * ReadValue8) - 1) * Math.Log10(ReadValue2));
            }

            default:
                throw new FormatException("Invalid decimal physical type.");
        }
    }

    /// <summary>Decodes signed physical integers.</summary>
    /// <param name="value">Physical value.</param>
    /// <param name="physical">Physical type.</param>
    /// <returns>The unscaled integer.</returns>
    /// <exception cref="FormatException">The physical value is invalid.</exception>
    private static BigInteger ReadDecimalInteger(object value, long physical) => value switch
    {
        int number when physical == 1 => new BigInteger(number),
        long number when physical == ReadValue2 => new BigInteger(number),
        byte[] bytes when physical is ReadValue6 or ReadValue7 && bytes.Length > 0 => ReadDecimalBinary(bytes),
        _ => throw new FormatException("Invalid decimal physical value."),
    };

    /// <summary>Bounds signed binary magnitude before arbitrary precision allocation.</summary>
    /// <param name="bytes">Signed big-endian integer.</param>
    /// <returns>The bounded unscaled integer.</returns>
    /// <exception cref="FormatException">The significant integer exceeds supported precision.</exception>
    private static BigInteger ReadDecimalBinary(byte[] bytes)
    {
        const int maximumSignificantBytes = 16;
        var offset = 0;
        while (offset < bytes.Length - 1 && ReadDecimalSignExtension(bytes[offset], bytes[offset + 1]))
        {
            offset++;
        }

        if (bytes.Length - offset > maximumSignificantBytes)
        {
            throw new FormatException("Decimal integer exceeds supported precision.");
        }

        return new(bytes.AsSpan(offset), isUnsigned: false, isBigEndian: true);
    }

    /// <summary>Identifies redundant two's complement sign bytes.</summary>
    /// <param name="first">Leading byte.</param>
    /// <param name="next">Following byte.</param>
    /// <returns>Whether the first byte is redundant.</returns>
    private static bool ReadDecimalSignExtension(byte first, byte next)
    {
        const int signMask = 128;
        return (first == 0 && (next & signMask) == 0) || (first == byte.MaxValue && (next & signMask) != 0);
    }

    /// <summary>Constructs an exact CLR decimal, or an exact SQL decimal beyond CLR decimal capacity.</summary>
    /// <param name="coefficient">Unscaled signed integer.</param>
    /// <param name="scale">Declared scale.</param>
    /// <param name="precisionLimit">Exclusive unscaled magnitude limit.</param>
    /// <returns>The exact value.</returns>
    /// <exception cref="FormatException">The value exceeds the declared precision.</exception>
    private static object ReadDecimalValue(BigInteger coefficient, long scale, BigInteger precisionLimit)
    {
        var declared = (int)scale;
        const int maximumScale = 28;
        const int wordBits = 32;
        const int coefficientBits = 96;
        const int radix = 10;
        var magnitude = BigInteger.Abs(coefficient);
        if (magnitude >= precisionLimit)
        {
            throw new FormatException("Decimal exceeds declared precision.");
        }

        scale = magnitude.IsZero ? Math.Min(scale, maximumScale) : scale;
        while (scale > 0 && (scale > maximumScale || magnitude >= (BigInteger.One << coefficientBits)) && magnitude % radix == 0)
        {
            magnitude /= radix;
            scale--;
        }

        if (scale > maximumScale || magnitude >= (BigInteger.One << coefficientBits))
        {
            return new SqlExactDecimal((Int128)coefficient, declared);
        }

        var mask = new BigInteger(uint.MaxValue);
        return new decimal(
            unchecked((int)(uint)(magnitude & mask)),
            unchecked((int)(uint)((magnitude >> wordBits) & mask)),
            unchecked((int)(uint)(magnitude >> (wordBits * ReadValue2))),
            coefficient.Sign < 0,
            (byte)scale);
    }
}
