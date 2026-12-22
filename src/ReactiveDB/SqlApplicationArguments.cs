// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Parses positional primitive literals for application table functions.</summary>
internal static class SqlApplicationArguments
{
    /// <summary>Diagnostic for invalid application function arguments.</summary>
    private const string InvalidArguments = "Expected application function arguments matching the declared primitive types.";

    /// <summary>Parses literals without evaluating expressions or converting quoted text.</summary>
    /// <param name="arguments">SQL text inside the call parentheses.</param>
    /// <param name="types">Exact declared CLR argument types.</param>
    /// <returns>Materialized argument values, including SQL nulls.</returns>
    /// <exception cref="FormatException">Arity, literal syntax, or an argument type is invalid.</exception>
    internal static object?[] Parse(string arguments, IReadOnlyList<Type> types)
    {
        var result = new object?[types.Count];
        if (arguments.AsSpan().IsWhiteSpace())
        {
            return types.Count == 0 ? result : throw new FormatException(InvalidArguments);
        }

        var start = 0;
        var position = 0;
        for (var index = 0; index <= arguments.Length; index++)
        {
            if (index < arguments.Length && arguments[index] == '\'')
            {
                index = QuoteEnd(arguments, index);
                continue;
            }

            if (index < arguments.Length && arguments[index] != ',')
            {
                continue;
            }

            if (position == types.Count)
            {
                throw new FormatException(InvalidArguments);
            }

            result[position] = Literal(arguments.AsSpan(start, index - start).Trim(), types[position]);
            position++;
            start = index + 1;
        }

        return position == types.Count ? result : throw new FormatException(InvalidArguments);
    }

    /// <summary>Skips quoted content while preserving doubled SQL quotes.</summary>
    /// <param name="text">Argument text.</param>
    /// <param name="start">Opening quote position.</param>
    /// <returns>Closing quote position.</returns>
    /// <exception cref="FormatException">The closing quote is missing.</exception>
    private static int QuoteEnd(string text, int start)
    {
        for (var index = start + 1; index < text.Length; index++)
        {
            if (text[index] != '\'')
            {
                continue;
            }

            if (index + 1 == text.Length || text[index + 1] != '\'')
            {
                return index;
            }

            index++;
        }

        throw new FormatException(InvalidArguments);
    }

    /// <summary>Parses a single literal using its declared primitive type.</summary>
    /// <param name="text">Trimmed SQL literal.</param>
    /// <param name="type">Declared CLR type.</param>
    /// <returns>A primitive value or null.</returns>
    /// <exception cref="FormatException">The literal does not match the declaration.</exception>
    private static object? Literal(ReadOnlySpan<char> text, Type type)
    {
        if (text.Equals("NULL", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (type == typeof(string))
        {
            return Text(text);
        }

        if (type == typeof(bool))
        {
            return bool.TryParse(text, out var boolean) ? boolean : throw new FormatException(InvalidArguments);
        }

        return Numeric(text, type);
    }

    /// <summary>Parses an unquoted numeric literal using its declared width.</summary>
    /// <param name="text">Trimmed numeric token.</param>
    /// <param name="type">Declared numeric CLR type.</param>
    /// <returns>The typed numeric value.</returns>
    /// <exception cref="FormatException">The numeric syntax, width, or type is invalid.</exception>
    private static object Numeric(ReadOnlySpan<char> text, Type type)
    {
        if (!NumericCharacters(text))
        {
            throw new FormatException(InvalidArguments);
        }

        return type switch
        {
            var value when value == typeof(int) && int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer) => integer,
            var value when value == typeof(long) && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer) => integer,
            var value when value == typeof(double) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) => number,
            var value when value == typeof(decimal) && decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) => number,
            _ => throw new FormatException(InvalidArguments),
        };
    }

    /// <summary>Restricts numeric tokens to SQL numeric literal characters.</summary>
    /// <param name="text">Candidate numeric token.</param>
    /// <returns>Whether every character is numeric syntax.</returns>
    private static bool NumericCharacters(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return false;
        }

        foreach (var character in text)
        {
            if (!char.IsAsciiDigit(character) && character is not ('+' or '-' or '.' or 'e' or 'E'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Validates SQL single quoting and unescapes doubled quotes.</summary>
    /// <param name="text">Candidate quoted literal.</param>
    /// <returns>Unquoted string value.</returns>
    /// <exception cref="FormatException">The quoted literal is malformed.</exception>
    private static string Text(ReadOnlySpan<char> text)
    {
        const int quotePair = 2;
        if (text.Length < quotePair || text[0] != '\'' || text[^1] != '\'')
        {
            throw new FormatException(InvalidArguments);
        }

        var content = text[1..^1];
        for (var index = 0; index < content.Length; index++)
        {
            if (content[index] != '\'')
            {
                continue;
            }

            index++;
            if (index == content.Length || content[index] != '\'')
            {
                throw new FormatException(InvalidArguments);
            }
        }

        return content.ToString().Replace("''", "'", StringComparison.Ordinal);
    }
}
