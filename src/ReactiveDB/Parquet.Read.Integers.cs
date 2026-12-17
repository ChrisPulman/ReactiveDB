// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Integer annotation conversion.</summary>
public static partial class Parquet
{
    /// <summary>Legacy unsigned byte annotation.</summary>
    private const int ReadUnsignedByte = 11;

    /// <summary>Legacy unsigned word annotation.</summary>
    private const int ReadUnsignedWord = 13;

    /// <summary>Legacy unsigned long annotation.</summary>
    private const int ReadUnsignedLong = 14;

    /// <summary>Legacy signed byte annotation.</summary>
    private const int ReadSignedByte = 15;

    /// <summary>Narrow signed width.</summary>
    private const int ReadShortBits = 16;

    /// <summary>Interprets integer annotations without losing unsigned high bits.</summary>
    /// <param name="field">Schema metadata.</param>
    /// <param name="values">Decoded physical values.</param>
    /// <exception cref="FormatException">Conflicting integer annotations.</exception>
    private static void ReadConvertIntegers(Dictionary<int, object> field, object?[] values)
    {
        var bits = 0L;
        var signed = true;
        if (field.ContainsKey(ReadValue6))
        {
            var converted = ReadNumber(field, ReadValue6);
            if (converted is >= ReadUnsignedByte and <= ReadConvertedInt64)
            {
                signed = converted >= ReadSignedByte;
                bits = ReadValue8 << (int)((converted - ReadUnsignedByte) % ReadValue4);
            }
        }

        if (field.TryGetValue(ReadLogicalTypeField, out var logical) && ReadStruct(logical).TryGetValue(ReadLogicalTypeField, out var integerValue))
        {
            var integer = ReadStruct(integerValue);
            var modernBits = ReadNumber(integer, 1);
            var modernSigned = (bool)integer[ReadValue2];
            if (field.ContainsKey(ReadValue6) && (bits != modernBits || signed != modernSigned))
            {
                throw new FormatException("Conflicting integer annotations.");
            }

            bits = modernBits;
            signed = modernSigned;
        }

        if (bits == 0)
        {
            return;
        }

        ReadIntegerValues(values, bits, signed);
    }

    /// <summary>Converts annotated physical integers.</summary>
    /// <param name="values">Values.</param>
    /// <param name="bits">Width.</param>
    /// <param name="signed">Signedness.</param>
    /// <exception cref="FormatException">Invalid integer range.</exception>
    private static void ReadIntegerValues(object?[] values, long bits, bool signed)
    {
        for (var index = 0; index < values.Length; index++)
        {
            if (values[index] is not { } value)
            {
                continue;
            }

            var number = Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture);
            if (ReadIntegerOutOfRange(number, bits, signed))
            {
                throw new FormatException("Integer value exceeds its annotated range.");
            }

            if (signed && bits < ReadInt32Bits)
            {
                values[index] = bits == ReadValue8 ? (object)(sbyte)number : (short)number;
            }
            else if (!signed)
            {
                values[index] = bits switch
                {
                    ReadInt64Bits => (object)unchecked((ulong)number),
                    ReadInt32Bits => unchecked((uint)(int)number),
                    ReadShortBits => (ushort)number,
                    _ => (byte)number,
                };
            }
        }
    }

    /// <summary>Checks narrow integer bounds.</summary>
    /// <param name="number">Physical value.</param>
    /// <param name="bits">Width.</param>
    /// <param name="signed">Signedness.</param>
    /// <returns>Whether the value is invalid.</returns>
    private static bool ReadIntegerOutOfRange(long number, long bits, bool signed) =>
        bits < ReadInt32Bits && (number < (signed ? -(1L << (int)(bits - 1)) : 0) || number > (1L << (int)(signed ? bits - 1 : bits)) - 1);
}
