// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Binds the supported deterministic SQLite generated-column functions.</summary>
internal static class SqliteGeneratedFunctions
{
    /// <summary>Validates a function and binds its already parsed arguments.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="arguments">Argument readers.</param>
    /// <returns>The bounded function reader.</returns>
    /// <exception cref="InvalidDataException">The function or argument count is unsupported.</exception>
    internal static Func<SqliteLogicalRow, object?> Bind(string name, Func<SqliteLogicalRow, object?>[] arguments)
    {
        var function = name.ToLowerInvariant();
        if (function is "coalesce" or "ifnull")
        {
            if (!ValidCount(function, arguments.Length))
            {
                throw new InvalidDataException("Invalid generated-column function argument count.");
            }

            return row => FirstValue(arguments, row);
        }

        return BindKey(function, arguments);
    }

    /// <summary>Changes ASCII letter case without modifying Unicode text.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="upper">Whether to convert to uppercase.</param>
    /// <returns>Converted text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string AsciiCase(string text, bool upper) => string.Create(text.Length, (text, upper), static (destination, state) =>
    {
        for (var index = 0; index < destination.Length; index++)
        {
            var character = state.text[index];
            if (state.upper && character is >= 'a' and <= 'z')
            {
                character = (char)(character - ('a' - 'A'));
            }
            else if (!state.upper && character is >= 'A' and <= 'Z')
            {
                character = (char)(character + ('a' - 'A'));
            }

            destination[index] = character;
        }
    });

    /// <summary>Routes text, binary and numeric key functions at bind time.</summary>
    /// <param name="function">Normalized function name.</param>
    /// <param name="arguments">Bound arguments.</param>
    /// <returns>The bound key reader.</returns>
    private static Func<SqliteLogicalRow, object?> BindKey(string function, Func<SqliteLogicalRow, object?>[] arguments)
    {
        if (function is "substr" or "substring")
        {
            return SqliteGeneratedSlice.Bind(arguments);
        }

        if (function is "trim" or "ltrim" or "rtrim")
        {
            return SqliteGeneratedTrim.Bind(function, arguments);
        }

        return function is "instr" or "replace" or "hex"
            ? SqliteGeneratedSearch.Bind(function, arguments)
            : BindUnary(function, arguments);
    }

    /// <summary>Validates and binds numeric, length and case functions.</summary>
    /// <param name="function">Normalized function name.</param>
    /// <param name="arguments">Bound arguments.</param>
    /// <returns>A unary row evaluator.</returns>
    /// <exception cref="InvalidDataException">The function or arity is unknown.</exception>
    private static Func<SqliteLogicalRow, object?> BindUnary(string function, Func<SqliteLogicalRow, object?>[] arguments)
    {
        if (arguments.Length != 1 || function is not ("abs" or "length" or "upper" or "lower"))
        {
            throw new InvalidDataException("Unsupported generated-column function or argument count.");
        }

        return row => Apply(function, arguments[0](row));
    }

    /// <summary>Validates the arity of the lazy functions.</summary>
    /// <param name="function">Function name.</param>
    /// <param name="count">Number of operands.</param>
    /// <returns>Whether the number of operands is valid.</returns>
    private static bool ValidCount(string function, int count)
    {
        const int minimum = 2;
        return function == "ifnull" ? count == minimum : count >= minimum;
    }

    /// <summary>Reads arguments lazily until a non-null value is found.</summary>
    /// <param name="arguments">Bound argument readers.</param>
    /// <param name="row">Current row.</param>
    /// <returns>The first non-null value, or null.</returns>
    private static object? FirstValue(Func<SqliteLogicalRow, object?>[] arguments, SqliteLogicalRow row)
    {
        foreach (var argument in arguments)
        {
            var value = argument(row);
            if (value is not null)
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Evaluates a validated unary function over supported SQLite storage values.</summary>
    /// <param name="function">Normalized function name.</param>
    /// <param name="value">Argument value.</param>
    /// <returns>The function result.</returns>
    /// <exception cref="InvalidDataException">The storage type or integer magnitude is unsupported.</exception>
    private static object? Apply(string function, object? value)
    {
        if (value is null)
        {
            return null;
        }

        return function switch
        {
            "abs" => value switch
            {
                long integer when integer != long.MinValue => (object)Math.Abs(integer),
                double real => Math.Abs(real),
                _ => throw new InvalidDataException("Unsupported SQLite abs argument or integer overflow."),
            },
            "length" => value switch
            {
                string text => TextLength(text),
                byte[] bytes => (long)bytes.Length,
                Blob blob => (long)blob.Bytes.Length,
                _ => throw new InvalidDataException("Unsupported SQLite length argument."),
            },
            _ => value is string text ? AsciiCase(text, function == "upper") : throw new InvalidDataException("Unsupported SQLite case-conversion argument."),
        };
    }

    /// <summary>Counts Unicode code points before the first embedded zero.</summary>
    /// <param name="text">SQLite text.</param>
    /// <returns>The SQLite text length.</returns>
    private static long TextLength(string text)
    {
        long length = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value == 0)
            {
                break;
            }

            length++;
        }

        return length;
    }
}
