// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Conversions between packed SQL bits and their supported carriers.</summary>
internal static class SqlBitConversion
{
    /// <summary>The number of bits in one byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Converts an exact carrier, binary text, bytes, or primitive integer to bits.</summary>
    /// <param name="value">The source value.</param>
    /// <returns>The immutable bit sequence.</returns>
    /// <exception cref="FormatException">The carrier or binary text is invalid.</exception>
    internal static BitString Convert(object value) => value switch
    {
        BitString bits => bits,
        string text => BitString.Parse(text),
        Blob blob => BitString.FromBytes(blob.Bytes, checked(blob.Bytes.Length * BitsPerByte)),
        byte[] bytes => BitString.FromBytes(bytes, checked(bytes.Length * BitsPerByte)),
        sbyte number => FromInteger(number),
        byte number => FromInteger(number),
        short number => FromInteger(number),
        ushort number => FromInteger(number),
        int number => FromInteger(number),
        uint number => FromInteger(number),
        long number => FromInteger(number),
        ulong number => FromInteger(number),
        Int128 number => FromInteger(number),
        UInt128 number => FromInteger(number),
        _ => throw new FormatException("The value cannot be converted to BIT."),
    };

    /// <summary>Creates a right aligned numeric byte representation, padding on the left.</summary>
    /// <param name="bits">The bit sequence.</param>
    /// <returns>The numeric bytes in big endian order.</returns>
    internal static byte[] Blob(BitString bits)
    {
        var bytes = new byte[bits.ByteCount];
        Align(bits, bytes);
        return bytes;
    }

    /// <summary>Converts bits to a bounded integer, interpreting a full signed width as two's complement.</summary>
    /// <typeparam name="T">The destination integer type.</typeparam>
    /// <param name="bits">The source bits.</param>
    /// <returns>The integer value.</returns>
    /// <exception cref="OverflowException">The value exceeds the destination range.</exception>
    internal static T Integer<T>(BitString bits)
        where T : IBinaryInteger<T>, IMinMaxValue<T>
    {
        var width = T.MaxValue.GetByteCount() * BitsPerByte;
        if (bits.Length > width)
        {
            throw new OverflowException("The BIT length exceeds the integer width.");
        }

        if (bits.Length == width)
        {
            return T.ReadBigEndian(bits.Bytes, !T.IsNegative(T.MinValue));
        }

        const int maximumBytes = 16;
        Span<byte> bytes = stackalloc byte[maximumBytes];
        Align(bits, bytes);
        return T.ReadBigEndian(bytes[..bits.ByteCount], isUnsigned: true);
    }

    /// <summary>Aligns the final logical bit to the low end of the last output byte.</summary>
    /// <param name="bits">Packed logical bits.</param>
    /// <param name="output">Destination with room for the packed bytes.</param>
    private static void Align(BitString bits, Span<byte> output)
    {
        var shift = (BitsPerByte - (bits.Length % BitsPerByte)) % BitsPerByte;
        if (shift == 0)
        {
            bits.Bytes.CopyTo(output);
            return;
        }

        var carry = 0;
        for (var index = 0; index < bits.ByteCount; index++)
        {
            var current = bits.Bytes[index];
            output[index] = (byte)(carry | (current >> shift));
            carry = current << (BitsPerByte - shift);
        }
    }

    /// <summary>Preserves the full two's complement width of a primitive integer.</summary>
    /// <typeparam name="T">The integer type.</typeparam>
    /// <param name="value">The integer value.</param>
    /// <returns>The full width bit sequence.</returns>
    private static BitString FromInteger<T>(T value)
        where T : IBinaryInteger<T>
    {
        var bytes = new byte[value.GetByteCount()];
        _ = value.WriteBigEndian(bytes);
        return new(bytes, bytes.Length * BitsPerByte);
    }
}
