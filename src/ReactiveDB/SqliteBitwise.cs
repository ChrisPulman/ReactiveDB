// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Applies SQLite signed integer operations to telemetry fields without narrowing shift counts.</summary>
internal static class SqliteBitwise
{
    /// <summary>Width of SQLite's integer storage class.</summary>
    private const int Width = sizeof(long) * 8;

    /// <summary>Recognizes the four binary operators sharing SQLite bitwise precedence.</summary>
    /// <param name="token">Candidate operator.</param>
    /// <returns>Whether the token is a bitwise operator.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsOperator(string token) => token is "&" or "|" or "<<" or ">>";

    /// <summary>Evaluates a bitwise operator after null propagation.</summary>
    /// <param name="op">Operator token.</param>
    /// <param name="left">Value or left mask.</param>
    /// <param name="right">Mask or signed shift count.</param>
    /// <returns>Signed integer result.</returns>
    /// <exception cref="NotSupportedException">The operator is unknown.</exception>
    internal static long Apply(string op, object left, object right)
    {
        var value = Integer(left);
        var operand = Integer(right);
        return op switch
        {
            "&" => value & operand,
            "|" => value | operand,
            "<<" => Shift(value, operand, true),
            ">>" => Shift(value, operand, false),
            _ => throw new NotSupportedException("Unsupported SQLite bitwise operator.")
        };
    }

    /// <summary>Converts numeric storage or reads a signed decimal prefix of text and blob storage.</summary>
    /// <param name="value">Non-null SQLite operand.</param>
    /// <returns>The saturated integer.</returns>
    /// <exception cref="NotSupportedException">The operand is not a SQLite storage value.</exception>
    internal static long Integer(object value) => value switch
    {
        long integer => integer,
        double real => SqliteGeneratedMath.Integer(real),
        string text => Prefix(text.AsSpan()),
        byte[] bytes => Prefix(bytes),
        Blob blob => Prefix(blob.Bytes),
        _ => throw new NotSupportedException("Unsupported SQLite bitwise operand.")
    };

    /// <summary>Reverses negative counts and saturates at the word width before negation.</summary>
    /// <param name="value">Signed word.</param>
    /// <param name="count">Signed distance.</param>
    /// <param name="left">Positive distances shift left.</param>
    /// <returns>Shifted bits with sign extension for right shifts.</returns>
    private static long Shift(long value, long count, bool left)
    {
        if (count < 0)
        {
            left = !left;
            count = count <= -Width ? Width : -count;
        }

        if (count >= Width)
        {
            return !left && value < 0 ? -1L : 0L;
        }

        return left ? value << (int)count : value >> (int)count;
    }

    /// <summary>Reads the leading signed decimal integer without converting the entire value to text.</summary>
    /// <typeparam name="T">UTF-16 character or blob byte.</typeparam>
    /// <param name="input">Stored value.</param>
    /// <returns>The integer prefix or zero when no digits follow the sign.</returns>
    private static long Prefix<T>(ReadOnlySpan<T> input)
        where T : unmanaged, IBinaryInteger<T>
    {
        var offset = 0;
        while (offset < input.Length && int.CreateChecked(input[offset]) is ' ' or >= '\t' and <= '\r')
        {
            offset++;
        }

        var sign = offset < input.Length ? int.CreateChecked(input[offset]) : 0;
        if (sign is '-' or '+')
        {
            offset++;
        }

        return Digits(input[offset..], sign == '-');
    }

    /// <summary>Accumulates a signed magnitude with saturation before multiplication.</summary>
    /// <typeparam name="T">Character or byte.</typeparam>
    /// <param name="input">Input following whitespace and the optional sign.</param>
    /// <param name="negative">Whether the sign is negative.</param>
    /// <returns>Signed integer prefix.</returns>
    private static long Digits<T>(ReadOnlySpan<T> input, bool negative)
        where T : unmanaged, IBinaryInteger<T>
    {
        const int radix = 10;
        long result = 0;
        foreach (var item in input)
        {
            var digit = int.CreateChecked(item) - '0';
            if (digit is < 0 or >= radix)
            {
                break;
            }

            if (result > (long.MaxValue - digit) / radix)
            {
                return negative ? long.MinValue : long.MaxValue;
            }

            result = (result * radix) + digit;
        }

        return negative ? -result : result;
    }
}
