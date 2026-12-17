// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Formats nonnegative integers in a positional base.</summary>
internal static class SqlToBase
{
    /// <summary>Binds the conversion function.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound function.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        const int required = 2;
        const int optional = 3;
        if (args.Count is not (required or optional))
        {
            throw new FormatException("TO_BASE requires two or three arguments.");
        }

        return row =>
        {
            var number = args[0](row);
            var radix = args[1](row);
            var minimum = args.Count == optional ? args[required](row) : 0L;
            return number is null || radix is null || minimum is null ? null : Format(number, radix, minimum);
        };
    }

    /// <summary>Formats and pads the value.</summary>
    /// <param name="number">Nonnegative integer.</param>
    /// <param name="radix">Base from 2 through 36.</param>
    /// <param name="minimum">Minimum width from 0 through 64.</param>
    /// <returns>Uppercase digits.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    private static string Format(object number, object radix, object minimum)
    {
        const int minimumBase = 2;
        const int maximumBase = 36;
        const int maximumLength = 64;
        var value = Integer(number);
        var baseValue = Integer(radix);
        var length = Integer(minimum);
        if (value < 0 || baseValue is < minimumBase or > maximumBase || length is < 0 or > maximumLength)
        {
            throw new FormatException("Invalid TO_BASE argument.");
        }

        Span<char> digits = stackalloc char[maximumLength];
        var index = digits.Length;
        do
        {
            index--;
            digits[index] = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ"[(int)(value % baseValue)];
            value /= baseValue;
        }
        while (value != 0);

        while (digits.Length - index < length)
        {
            index--;
            digits[index] = '0';
        }

        return new(digits[index..]);
    }

    /// <summary>Accepts integral values without floating point rounding.</summary>
    /// <param name="value">Input value.</param>
    /// <returns>Integer value.</returns>
    /// <exception cref="FormatException">Input is not an integer.</exception>
    private static long Integer(object value) => value switch
    {
        byte v => v,
        sbyte v => v,
        short v => v,
        ushort v => v,
        int v => v,
        uint v => v,
        long v => v,
        _ => throw new FormatException("TO_BASE arguments must be integers."),
    };
}
