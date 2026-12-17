// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Bounded regular expression replacement.</summary>
internal static class SqlRegexReplace
{
    /// <summary>Binds replacement arguments.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Arguments.</param>
    /// <returns>Replacement reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        const int minimum = 3;
        const int maximum = 4;
        if (args.Count is < minimum or > maximum)
        {
            throw new FormatException("REGEXP_REPLACE requires text, pattern, replacement and optional flags.");
        }

        var cache = new SqlRegex(false);
        return row => Replace(cache, args[0](row), args[1](row), args[2](row), args.Count == maximum ? args[minimum](row) : string.Empty);
    }

    /// <summary>Replaces matching spans.</summary>
    /// <param name="cache">Pattern cache.</param>
    /// <param name="input">Input text.</param>
    /// <param name="pattern">Search expression.</param>
    /// <param name="replacement">Replacement template.</param>
    /// <param name="options">Option letters.</param>
    /// <returns>Replaced text or null.</returns>
    /// <exception cref="FormatException">Invalid options.</exception>
    private static string? Replace(SqlRegex cache, object? input, object? pattern, object? replacement, object? options)
    {
        if (input is null || pattern is null || replacement is null || options is null)
        {
            return null;
        }

        var (ignoreCase, literal, global) = Options(SqlMath.Text(options)!);

        var text = SqlMath.Text(input)!;
        var expression = SqlMath.Text(pattern)!;
        var template = SqlMath.Text(replacement)!;
        var matcher = Resolve(cache, expression, literal, ignoreCase);
        var result = new StringBuilder();
        var copied = 0;
        var offset = 0;
        while (offset <= text.Length && matcher.Find(text, offset) is { } match)
        {
            _ = result.Append(text.AsSpan(copied, match.Start - copied));
            Expand(result, template, match.Captures);
            copied = match.End;
            if (!global || match.End == text.Length)
            {
                break;
            }

            offset = match.End;
            if (match.Start != match.End)
            {
                continue;
            }

            _ = Rune.DecodeFromUtf16(text.AsSpan(offset), out _, out var width);
            offset += width;
        }

        return result.Append(text.AsSpan(copied)).ToString();
    }

    /// <summary>Resolves a literal or regex pattern.</summary>
    /// <param name="cache">Pattern cache.</param>
    /// <param name="expression">Expression.</param>
    /// <param name="literal">Literal mode.</param>
    /// <param name="ignoreCase">Case mode.</param>
    /// <returns>Matcher.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlNamePattern Resolve(SqlRegex cache, string expression, bool literal, bool ignoreCase) =>
        cache.Resolve(literal ? SqlRegexEscape.Escape(expression) : expression, ignoreCase);

    /// <summary>Parses matching options.</summary>
    /// <param name="flags">Option letters.</param>
    /// <returns>Matching modes.</returns>
    /// <exception cref="FormatException">Invalid option.</exception>
    private static (bool IgnoreCase, bool Literal, bool Global) Options(string flags)
    {
        var ignoreCase = false;
        var literal = false;
        var global = false;
        foreach (var flag in flags)
        {
            switch (flag)
            {
                case 'i':
                {
                    ignoreCase = true;
                    break;
                }

                case 'c':
                {
                    ignoreCase = false;
                    break;
                }

                case 'l':
                {
                    literal = true;
                    break;
                }

                case 'g':
                {
                    global = true;
                    break;
                }

                default: throw new FormatException("Unsupported regex replacement option.");
            }
        }

        return (ignoreCase, literal, global);
    }

    /// <summary>Expands numeric capture references and escaped backslashes.</summary>
    /// <param name="result">Output buffer.</param>
    /// <param name="template">Replacement template.</param>
    /// <param name="captures">Matched groups.</param>
    /// <exception cref="FormatException">Invalid replacement escape.</exception>
    private static void Expand(StringBuilder result, string template, string[] captures)
    {
        for (var index = 0; index < template.Length; index++)
        {
            var character = template[index];
            if (character != '\\')
            {
                _ = result.Append(character);
                continue;
            }

            index++;
            if (index == template.Length)
            {
                throw new FormatException("Incomplete replacement escape.");
            }

            character = template[index];
            if (character == '\\')
            {
                _ = result.Append(character);
            }
            else if (character is >= '0' and <= '9' && character - '0' < captures.Length)
            {
                _ = result.Append(captures[character - '0']);
            }
            else
            {
                throw new FormatException("Invalid replacement capture or escape.");
            }
        }
    }
}
