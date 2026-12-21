// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Writes canonical, prefix-free ordering keys for exact numeric values.</summary>
internal static class SqlVariantNumericKey
{
    /// <summary>Writes a sign, ordered decimal exponent, and terminated significant digits.</summary>
    /// <param name="writer">Destination buffer.</param>
    /// <param name="value">An exact integer or decimal value.</param>
    internal static void Write(ArrayBufferWriter<byte> writer, object value)
    {
        var (coefficient, scale) = value is decimal or ExactDecimal ? SqlExactDecimal.Parts(value) : (Integer(value), 0);
        var sign = coefficient.Sign;
        writer.GetSpan(1)[0] = (byte)(sign + 1);
        writer.Advance(1);
        if (sign == 0)
        {
            return;
        }

        var digits = BigInteger.Abs(coefficient).ToString(CultureInfo.InvariantCulture);
        var length = digits.Length;
        while (length > 1 && digits[length - 1] == '0')
        {
            length--;
        }

        var destination = writer.GetSpan(sizeof(long) + length + 1);
        BinaryPrimitives.WriteUInt64BigEndian(destination, unchecked((ulong)((long)digits.Length - scale)) ^ (1UL << 63));
        for (var i = 0; i < length; i++)
        {
            destination[sizeof(long) + i] = (byte)(digits[i] - '0' + 1);
        }

        destination[sizeof(long) + length] = 0;
        var count = sizeof(long) + length + 1;
        if (sign < 0)
        {
            for (var i = 0; i < count; i++)
            {
                destination[i] = (byte)~destination[i];
            }
        }

        writer.Advance(count);
    }

    /// <summary>Widens supported integer representations without loss.</summary>
    /// <param name="value">The integer value.</param>
    /// <returns>The exact integer.</returns>
    /// <exception cref="ArgumentException">Unsupported scalar.</exception>
    private static BigInteger Integer(object value) => value switch
    {
        sbyte number => number,
        byte number => number,
        short number => number,
        ushort number => number,
        int number => number,
        uint number => number,
        long number => number,
        ulong number => number,
        Int128 number => (BigInteger)number,
        UInt128 number => (BigInteger)number,
        BigInteger number => number,
        _ => throw new ArgumentException("An exact numeric value is required.", nameof(value))
    };
}
