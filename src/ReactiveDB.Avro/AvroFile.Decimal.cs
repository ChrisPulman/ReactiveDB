// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Compiles Avro decimal logical values.</summary>
public static partial class AvroFile
{
    /// <summary>Base-ten logarithm of two, used only to validate fixed schema capacity.</summary>
    private const decimal DecimalLogTwo = 0.3010299956639811952137388947M;

    /// <summary>Bits per byte.</summary>
    private const int DecimalBitsPerByte = 8;

    /// <summary>Decimal radix for exact boundary checks.</summary>
    private const int DecimalRadix = 10;

    /// <summary>Fixed-size Avro physical type name.</summary>
    private const string DecimalFixedKind = "fixed";

    /// <summary>Compiles a valid decimal annotation, otherwise retaining the physical type.</summary>
    /// <param name="schema">Annotated schema object.</param>
    /// <param name="kind">Underlying Avro type.</param>
    /// <param name="size">Validated fixed size, or zero for bytes.</param>
    /// <returns>The logical codec, or null for an invalid annotation.</returns>
    private static Logical? DecimalLogical(JsonElement schema, string kind, int size)
    {
        if (DecimalParameters(schema, kind, size) is not { } parameters)
        {
            return null;
        }

        var (precision, scale) = parameters;
        var width = kind == DecimalFixedKind ? size : 0;
        return CodecFor(
            (source, token) => width == 0 ? Bytes(source, token) : Fixed(source, width, token),
            value => DecimalDecode(value, precision, scale),
            value => DecimalEncode(value, precision, scale, width));
    }

    /// <summary>Checks that a decimal fits the declared physical type.</summary>
    /// <param name="schema">Decimal declaration.</param>
    /// <param name="kind">Physical type.</param>
    /// <param name="size">Fixed width or zero.</param>
    /// <returns>Valid precision and scale, otherwise null.</returns>
    private static (int Precision, int Scale)? DecimalParameters(JsonElement schema, string kind, int size)
    {
        if (kind is not ("bytes" or DecimalFixedKind) || !DecimalAnnotation(schema, out var precision, out var scale))
        {
            return null;
        }

        return kind == DecimalFixedKind && precision > DecimalFixedPrecision(size) ? null : (precision, scale);
    }

    /// <summary>Reads decimal precision and scale from an annotation.</summary>
    /// <param name="schema">Annotated schema.</param>
    /// <param name="precision">Declared precision.</param>
    /// <param name="scale">Declared scale.</param>
    /// <returns>Whether the annotation is valid.</returns>
    private static bool DecimalAnnotation(JsonElement schema, out int precision, out int scale)
    {
        precision = 0;
        scale = 0;
        return schema.TryGetProperty(nameof(precision), out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out precision) && precision > 0 && DecimalScale(schema, precision, out scale);
    }

    /// <summary>Reads the optional scale and checks the declared precision.</summary>
    /// <param name="schema">Annotated schema.</param>
    /// <param name="precision">Declared precision.</param>
    /// <param name="scale">Validated scale.</param>
    /// <returns>Whether the scale is valid.</returns>
    private static bool DecimalScale(JsonElement schema, int precision, out int scale)
    {
        scale = 0;
        return !schema.TryGetProperty(nameof(scale), out var value)
            || (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out scale) && scale >= 0 && scale <= precision);
    }

    /// <summary>Computes the largest precision representable by a signed fixed value.</summary>
    /// <param name="size">Fixed width in bytes.</param>
    /// <returns>Maximum number of decimal digits.</returns>
    private static int DecimalFixedPrecision(int size) => (int)decimal.Floor((((long)size * DecimalBitsPerByte) - 1) * DecimalLogTwo);

    /// <summary>Decodes a signed big-endian two's-complement integer.</summary>
    /// <param name="bytes">Physical bytes.</param>
    /// <param name="precision">Allowed decimal digits.</param>
    /// <param name="scale">Declared scale.</param>
    /// <returns>Exact decimal value.</returns>
    /// <exception cref="InvalidDataException">The bytes or precision are invalid.</exception>
    private static AvroDecimal DecimalDecode(byte[] bytes, int precision, int scale)
    {
        if (bytes.Length == 0)
        {
            throw new InvalidDataException("Invalid Avro decimal bytes.");
        }

        var unscaled = new BigInteger(bytes, isUnsigned: false, isBigEndian: true);
        DecimalCheckPrecision(unscaled, precision);
        return new(unscaled, scale);
    }

    /// <summary>Encodes an exact decimal with sign extension for fixed storage.</summary>
    /// <param name="value">Logical decimal value.</param>
    /// <param name="precision">Allowed decimal digits.</param>
    /// <param name="scale">Required scale.</param>
    /// <param name="width">Fixed byte width or zero for bytes.</param>
    /// <returns>Encoded physical bytes.</returns>
    /// <exception cref="InvalidDataException">The type, scale, precision or width is invalid.</exception>
    private static byte[] DecimalEncode(object? value, int precision, int scale, int width)
    {
        if (value is not AvroDecimal number || number.Scale != scale)
        {
            throw new InvalidDataException("Invalid Avro decimal value or scale.");
        }

        CheckSize(number.UnscaledValue.GetByteCount());
        DecimalCheckPrecision(number.UnscaledValue, precision);
        if (width == 0)
        {
            return number.UnscaledValue.ToByteArray(isUnsigned: false, isBigEndian: true);
        }

        var result = new byte[width];
        if (number.UnscaledValue.Sign < 0)
        {
            System.Array.Fill(result, byte.MaxValue);
        }

        var tail = result.AsSpan(width - number.UnscaledValue.GetByteCount());
        _ = number.UnscaledValue.TryWriteBytes(tail, out _, isUnsigned: false, isBigEndian: true);
        return result;
    }

    /// <summary>Rejects values exceeding declared decimal precision.</summary>
    /// <param name="value">Unscaled integer.</param>
    /// <param name="precision">Maximum digits.</param>
    /// <exception cref="InvalidDataException">The integer has too many digits.</exception>
    private static void DecimalCheckPrecision(BigInteger value, int precision)
    {
        var magnitude = BigInteger.Abs(value);
        var bits = magnitude.GetBitLength();
        if (bits * DecimalLogTwo <= precision)
        {
            return;
        }

        // Compute the exact bound only when its bit length matches the supplied value.
        if ((bits - 1) * DecimalLogTwo >= precision || magnitude >= BigInteger.Pow(DecimalRadix, precision))
        {
            throw new InvalidDataException("Avro decimal exceeds its declared precision.");
        }
    }
}
