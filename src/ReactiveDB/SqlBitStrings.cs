// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Bit sequence scalar functions.</summary>
internal static class SqlBitStrings
{
    /// <summary>Binds bit sequence operations.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Bound evaluator.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is "UNBIN" or "FROM_BINARY")
        {
            if (args.Count != 1)
            {
                throw new FormatException("Invalid binary decoding function arity.");
            }

            return row => Decode(args[0](row));
        }

        if (name is not ("BITSTRING" or "BIT_POSITION" or "GET_BIT" or "SET_BIT"))
        {
            return null;
        }

        const int triple = 3;
        const int pair = 2;
        if (args.Count != (name == "SET_BIT" ? triple : pair))
        {
            throw new FormatException("Invalid bit function arity.");
        }

        return row =>
        {
            var values = new object?[args.Count];
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = args[i](row);
            }

            if (Array.Exists(values, static value => value is null))
            {
                return null;
            }

            if (name == "BIT_POSITION")
            {
                return Validate(values[1]!).IndexOf(Validate(values[0]!), StringComparison.Ordinal) + 1;
            }

            var bits = Validate(values[0]!);
            var index = Convert.ToInt32(values[1], CultureInfo.InvariantCulture);
            if (name == "BITSTRING")
            {
                return Pad(bits, index);
            }

            if (index < 0 || index >= bits.Length)
            {
                throw new FormatException("Bit index is out of range.");
            }

            return name == "GET_BIT" ? (object)(bits[index] - '0') : Replace(bits, index, Convert.ToInt32(values[2], CultureInfo.InvariantCulture));
        };
    }

    /// <summary>Decodes binary digits into bytes, padding the first byte on the left.</summary>
    /// <param name="value">Binary text or null.</param>
    /// <returns>Decoded bytes or null.</returns>
    private static byte[]? Decode(object? value)
    {
        if (value is null)
        {
            return null;
        }

        const int bitsPerByte = 8;
        var bits = Validate(value);
        var bytes = new byte[(bits.Length / bitsPerByte) + (bits.Length % bitsPerByte == 0 ? 0 : 1)];
        var offset = (bitsPerByte - (bits.Length % bitsPerByte)) % bitsPerByte;
        for (var i = 0; i < bits.Length; i++)
        {
            var position = i + offset;
            bytes[position / bitsPerByte] = (byte)((bytes[position / bitsPerByte] << 1) | (bits[i] - '0'));
        }

        return bytes;
    }

    /// <summary>Pads a bit sequence.</summary>
    /// <param name="bits">Binary text.</param>
    /// <param name="length">Target length.</param>
    /// <returns>Padded text.</returns>
    /// <exception cref="FormatException">Length is too small.</exception>
    private static string Pad(string bits, int length)
    {
        if (length < bits.Length)
        {
            throw new FormatException("Bit length cannot be shorter than its input.");
        }

        return bits.PadLeft(length, '0');
    }

    /// <summary>Replaces one bit.</summary>
    /// <param name="bits">Binary text.</param>
    /// <param name="index">Position.</param>
    /// <param name="value">New bit.</param>
    /// <returns>New binary text.</returns>
    /// <exception cref="FormatException">Invalid replacement.</exception>
    private static string Replace(string bits, int index, int value)
    {
        if (value is not (0 or 1))
        {
            throw new FormatException("Bit value must be zero or one.");
        }

        return string.Create(bits.Length, (bits, index, value), static (span, state) =>
        {
            state.bits.AsSpan().CopyTo(span);
            span[state.index] = (char)('0' + state.value);
        });
    }

    /// <summary>Validates binary text.</summary>
    /// <param name="value">Input value.</param>
    /// <returns>Binary text.</returns>
    /// <exception cref="FormatException">Invalid bit text.</exception>
    private static string Validate(object value)
    {
        if (value is not string bits || bits.AsSpan().ContainsAnyExcept('0', '1'))
        {
            throw new FormatException("Expected a binary bit sequence.");
        }

        return bits;
    }
}
