// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Evaluates deterministic SQLite substring searches and key transformations.</summary>
internal static class SqliteGeneratedSearch
{
    /// <summary>Binds the validated function name once for a generated column or index cursor.</summary>
    /// <param name="function">Normalized function name.</param>
    /// <param name="arguments">Bound operands.</param>
    /// <returns>A row evaluator.</returns>
    /// <exception cref="InvalidDataException">The argument count is incorrect.</exception>
    internal static Func<SqliteLogicalRow, object?> Bind(string function, Func<SqliteLogicalRow, object?>[] arguments)
    {
        const int pair = 2;
        const int triple = 3;
        return (function, arguments.Length) switch
        {
            ("instr", pair) => row => Position(arguments[0](row), arguments[1](row)),
            ("replace", triple) => row => Replace(arguments[0](row), arguments[1](row), arguments[pair](row)),
            ("hex", 1) => row => Hex(arguments[0](row)),
            _ => throw new InvalidDataException("Incorrect SQLite search function argument count."),
        };
    }

    /// <summary>Reads a binary storage value without copying bytes.</summary>
    /// <param name="value">Non-null cell.</param>
    /// <returns>The original byte span.</returns>
    /// <exception cref="InvalidDataException">Text conversion would be required.</exception>
    private static ReadOnlySpan<byte> Bytes(object value) => value switch
    {
        Blob blob => blob.Bytes,
        byte[] bytes => bytes,
        _ => throw new InvalidDataException("Expected a SQLite binary value."),
    };

    /// <summary>Finds a one-based scalar or byte position, including embedded zeros.</summary>
    /// <param name="value">Haystack.</param>
    /// <param name="pattern">Needle.</param>
    /// <returns>Position, zero if absent, or SQL null.</returns>
    private static long? Position(object? value, object? pattern)
    {
        if (value is null || pattern is null)
        {
            return null;
        }

        if (value is not string text || pattern is not string needle)
        {
            return Bytes(value).IndexOf(Bytes(pattern)) + 1L;
        }

        var offset = text.IndexOf(needle, StringComparison.Ordinal);
        if (offset < 0)
        {
            return 0;
        }

        var position = 1L;
        foreach (var rune in text.AsSpan(0, offset).EnumerateRunes())
        {
            position++;
        }

        return position;
    }

    /// <summary>Replaces nonoverlapping ordinal matches within the generated text budget.</summary>
    /// <param name="value">Original text.</param>
    /// <param name="pattern">Search text.</param>
    /// <param name="replacement">Substitute text.</param>
    /// <returns>Rewritten text or null.</returns>
    /// <exception cref="InvalidDataException">An operand requires type conversion.</exception>
    /// <exception cref="InvalidOperationException">The output would exceed the generated text limit.</exception>
    private static string? Replace(object? value, object? pattern, object? replacement)
    {
        if (value is null || pattern is null)
        {
            return null;
        }

        if (value is not string text || pattern is not string needle)
        {
            throw new InvalidDataException("SQLite replace requires text operands.");
        }

        return needle.Length == 0 || needle[0] == '\0' ? text : Substitute(text, needle, replacement);
    }

    /// <summary>Checks the output size before expanding a nonempty search pattern.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="needle">Search text.</param>
    /// <param name="replacement">Replacement cell.</param>
    /// <returns>New text or SQL null.</returns>
    /// <exception cref="InvalidDataException">The replacement requires coercion.</exception>
    /// <exception cref="InvalidOperationException">The generated text limit would be exceeded.</exception>
    private static string? Substitute(string text, string needle, object? replacement)
    {
        if (replacement is null)
        {
            return null;
        }

        if (replacement is not string substitute)
        {
            throw new InvalidDataException("SQLite replace requires a text replacement.");
        }

        if (text.Length + (((long)substitute.Length - needle.Length) * text.AsSpan().Count(needle.AsSpan())) > SqliteGeneratedMath.MaximumTextLength)
        {
            throw new InvalidOperationException("SQLite generated text exceeds the output limit.");
        }

        return text.Replace(needle, substitute, StringComparison.Ordinal);
    }

    /// <summary>Formats a binary key using uppercase hexadecimal digits.</summary>
    /// <param name="value">Binary operand or null.</param>
    /// <returns>Two characters per byte, empty for null.</returns>
    /// <exception cref="InvalidOperationException">The encoded result exceeds the generated text limit.</exception>
    private static string Hex(object? value)
    {
        const int digitsPerByte = 2;
        var bytes = value is null ? default : Bytes(value);
        return bytes.Length <= SqliteGeneratedMath.MaximumTextLength / digitsPerByte
            ? Convert.ToHexString(bytes)
            : throw new InvalidOperationException("SQLite generated text exceeds the output limit.");
    }
}
