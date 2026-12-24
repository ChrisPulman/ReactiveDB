// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Binds SQLite text trimming over Unicode scalar character sets.</summary>
internal static class SqliteGeneratedTrim
{
    /// <summary>Validates a lowercase trim name and its text argument readers.</summary>
    /// <param name="function">Lowercase SQLite function name.</param>
    /// <param name="arguments">One text reader and an optional character-set reader.</param>
    /// <returns>The row evaluator.</returns>
    /// <exception cref="InvalidDataException">The name, arity, or evaluated storage class is unsupported.</exception>
    internal static Func<SqliteLogicalRow, object?> Bind(string function, Func<SqliteLogicalRow, object?>[] arguments)
    {
        const int maximumArguments = 2;
        if (function is not ("trim" or "ltrim" or "rtrim") || arguments.Length is < 1 or > maximumArguments)
        {
            throw new InvalidDataException("Unsupported SQLite trim function or argument count.");
        }

        return row => Apply(function, arguments[0](row), arguments.Length == maximumArguments ? arguments[1](row) : " ");
    }

    /// <summary>Removes members of the supplied scalar set from the requested ends.</summary>
    /// <param name="function">Validated function name.</param>
    /// <param name="value">Text storage value.</param>
    /// <param name="characters">Character-set storage value.</param>
    /// <returns>Trimmed text or null.</returns>
    /// <exception cref="InvalidDataException">An operand is not text.</exception>
    private static string? Apply(string function, object? value, object? characters)
    {
        if (value is null || characters is null)
        {
            return null;
        }

        if (value is not string text || characters is not string set)
        {
            throw new InvalidDataException("SQLite trim requires text arguments.");
        }

        var terminator = set.IndexOf('\0');
        if (terminator >= 0)
        {
            set = set[..terminator];
        }

        return set == " "
            ? function switch
            {
                "ltrim" => text.TrimStart(' '),
                "rtrim" => text.TrimEnd(' '),
                _ => text.Trim(' '),
            }
            : TrimScalars(function, text, set);
    }

    /// <summary>Trims an explicit Unicode scalar set.</summary>
    /// <param name="function">Requested ends.</param>
    /// <param name="text">Input text.</param>
    /// <param name="set">Removable scalar set.</param>
    /// <returns>Trimmed text.</returns>
    private static string TrimScalars(string function, string text, string set)
    {
        var start = 0;
        var end = text.Length;
        if (function != "rtrim")
        {
            while (start < end)
            {
                _ = Rune.DecodeFromUtf16(text.AsSpan(start, end - start), out var scalar, out var consumed);
                if (!Contains(set, scalar))
                {
                    break;
                }

                start += consumed;
            }
        }

        if (function != "ltrim")
        {
            while (start < end)
            {
                _ = Rune.DecodeLastFromUtf16(text.AsSpan(start, end - start), out var scalar, out var consumed);
                if (!Contains(set, scalar))
                {
                    break;
                }

                end -= consumed;
            }
        }

        return text[start..end];
    }

    /// <summary>Searches a scalar set without allocating a per-row lookup structure.</summary>
    /// <param name="set">Character-set text.</param>
    /// <param name="value">Scalar to locate.</param>
    /// <returns>Whether the scalar is a member of the set.</returns>
    private static bool Contains(string set, Rune value)
    {
        foreach (var scalar in set.EnumerateRunes())
        {
            if (scalar == value)
            {
                return true;
            }
        }

        return false;
    }
}
