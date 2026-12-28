// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Splits text at ordinal delimiters.</summary>
internal static class SqlTextSplit
{
    /// <summary>Binds delimiter functions.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Reader or null.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (SqlTextConcat.Bind(name, args) is { } pathReader)
        {
            return pathReader;
        }

        var part = name == "SPLIT_PART";
        if (!part && name is not ("STRING_SPLIT" or "STR_SPLIT" or "STRING_TO_ARRAY" or "SPLIT"))
        {
            return null;
        }

        const int pair = 2;
        if (args.Count != (part ? pair + 1 : pair))
        {
            throw new FormatException("Invalid split arguments.");
        }

        if (part)
        {
            return row => Extract(args[0](row), args[1](row), args[pair](row));
        }

        return row => args[0](row) is { } value ? Array.AsReadOnly(Split(SqlMath.Text(value)!, args[1](row) is { } separator ? SqlMath.Text(separator) : null)) : null;
    }

    /// <summary>Splits text into immutable output elements.</summary>
    /// <param name="text">Input.</param>
    /// <param name="delimiter">Delimiter or null.</param>
    /// <returns>Fields.</returns>
    private static object?[] Split(string text, string? delimiter)
    {
        if (delimiter is null)
        {
            return [text];
        }

        if (delimiter.Length != 0)
        {
            var span = text.AsSpan();
            var separator = delimiter.AsSpan();
            var fields = new object?[span.Count(separator) + 1];
            var index = 0;
            foreach (var range in span.Split(separator))
            {
                fields[index] = span[range].ToString();
                index++;
            }

            return fields;
        }

        var result = new List<object?>();
        foreach (var rune in text.EnumerateRunes())
        {
            result.Add(rune.ToString());
        }

        return result.ToArray();
    }

    /// <summary>Reads a one-based field with negative positions from the end.</summary>
    /// <param name="value">Input.</param>
    /// <param name="delimiter">Delimiter.</param>
    /// <param name="position">Field number.</param>
    /// <returns>Field or null.</returns>
    /// <exception cref="FormatException">The position is zero.</exception>
    private static string? Extract(object? value, object? delimiter, object? position)
    {
        if (value is null || delimiter is null || position is null)
        {
            return null;
        }

        var index = Convert.ToInt64(position, CultureInfo.InvariantCulture);
        if (index == 0)
        {
            throw new FormatException("A split_part position counts from 1, or from -1 at the end. It cannot be 0.");
        }

        var text = SqlMath.Text(value)!;
        var separator = SqlMath.Text(delimiter)!;
        return separator.Length == 0 ? Scalar(text, index) : Field(text, separator, index);
    }

    /// <summary>Locates a Unicode scalar without allocating intervening strings.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="index">Signed one-based position.</param>
    /// <returns>Selected scalar or an empty string.</returns>
    private static string Scalar(string text, long index)
    {
        if (index < 0)
        {
            index++;
            foreach (var rune in text.EnumerateRunes())
            {
                index++;
            }
        }

        foreach (var rune in text.EnumerateRunes())
        {
            if (index == 1)
            {
                return rune.ToString();
            }

            index--;
        }

        return string.Empty;
    }

    /// <summary>Scans only as far as the selected field without allocating other fields.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="separator">Non-empty delimiter.</param>
    /// <param name="index">Signed one-based position.</param>
    /// <returns>Selected field or an empty string.</returns>
    private static string Field(ReadOnlySpan<char> text, ReadOnlySpan<char> separator, long index)
    {
        if (index < 0)
        {
            const long fromEnd = 2;
            index += text.Count(separator) + fromEnd;
        }

        foreach (var range in text.Split(separator))
        {
            if (index == 1)
            {
                return text[range].ToString();
            }

            index--;
        }

        return string.Empty;
    }
}
