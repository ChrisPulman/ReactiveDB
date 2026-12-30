// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Bit sequence scalar functions.</summary>
internal static class SqlBitStrings
{
    /// <summary>SQL function for replacing a bit.</summary>
    private const string SetBitName = "SET_BIT";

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

        if (name is not ("BITSTRING" or "BIT_POSITION" or "GET_BIT" or SetBitName))
        {
            return null;
        }

        const int triple = 3;
        const int pair = 2;
        if (args.Count != (name == SetBitName ? triple : pair))
        {
            throw new FormatException("Invalid bit function arity.");
        }

        return row =>
        {
            var first = args[0](row);
            var second = args[1](row);
            var third = name == SetBitName ? args[2](row) : null;
            if (first is null || second is null || (name == SetBitName && third is null))
            {
                return null;
            }

            if (name == "BIT_POSITION")
            {
                return Validate(second).IndexOf(Validate(first)) + 1;
            }

            var bits = Validate(first);
            var index = Convert.ToInt32(second, CultureInfo.InvariantCulture);
            if (name == "BITSTRING")
            {
                return Pad(bits, index);
            }

            if (index < 0 || index >= bits.Length)
            {
                throw new FormatException("Bit index is out of range.");
            }

            return name == "GET_BIT" ? (object)(bits[index] ? 1 : 0) : Replace(bits, index, Convert.ToInt32(third, CultureInfo.InvariantCulture));
        };
    }

    /// <summary>Decodes binary digits into bytes, padding the first byte on the left.</summary>
    /// <param name="value">Binary text or null.</param>
    /// <returns>Decoded bytes or null.</returns>
    private static Blob? Decode(object? value) => value is null ? null : new Blob(SqlBitConversion.Blob(Validate(value)));

    /// <summary>Pads a bit sequence.</summary>
    /// <param name="bits">Binary text.</param>
    /// <param name="length">Target length.</param>
    /// <returns>Padded text.</returns>
    /// <exception cref="FormatException">Length is too small.</exception>
    private static BitString Pad(BitString bits, int length)
    {
        if (length < bits.Length)
        {
            throw new FormatException("Bit length cannot be shorter than its input.");
        }

        return bits.PadLeft(length);
    }

    /// <summary>Replaces one bit.</summary>
    /// <param name="bits">Binary text.</param>
    /// <param name="index">Position.</param>
    /// <param name="value">New bit.</param>
    /// <returns>New binary text.</returns>
    /// <exception cref="FormatException">Invalid replacement.</exception>
    private static BitString Replace(BitString bits, int index, int value)
    {
        if (value is not (0 or 1))
        {
            throw new FormatException("Bit value must be zero or one.");
        }

        return bits.SetBit(index, value == 1);
    }

    /// <summary>Validates binary text.</summary>
    /// <param name="value">Input value.</param>
    /// <returns>Binary text.</returns>
    /// <exception cref="FormatException">Invalid bit text.</exception>
    private static BitString Validate(object value) => value switch
    {
        BitString bits => bits,
        string text => BitString.Parse(text),
        _ => throw new FormatException("Expected a binary bit sequence."),
    };
}
