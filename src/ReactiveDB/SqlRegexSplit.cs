// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Splits text around bounded regular-expression matches.</summary>
internal static class SqlRegexSplit
{
    /// <summary>Binds the split arguments.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">SQL function name.</param>
    /// <param name="args">Input expressions.</param>
    /// <returns>Bound reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "REGEXP_REPLACE")
        {
            return SqlRegexReplace.Bind(args);
        }

        if (name == "REGEXP_ESCAPE")
        {
            return BindEscape(args);
        }

        if (name is not ("STRING_SPLIT_REGEX" or "STR_SPLIT_REGEX" or "REGEXP_SPLIT_TO_ARRAY"))
        {
            return null;
        }

        const int minimum = 2;
        const int maximum = 3;
        if (args.Count is < minimum or > maximum)
        {
            throw new FormatException("Regex split requires text, pattern and optional flags.");
        }

        var cache = new SqlRegex(false);
        object? Read(T row) => Split(cache, args[0](row), args[1](row), args.Count == maximum ? args[2](row) : string.Empty) is { } fields ? Array.AsReadOnly(fields) : null;

        if (!args.TrueForAll(static operand => operand.Target is SqlLiteralReader<T>))
        {
            return Read;
        }

        // Literal readers ignore the row. Defer evaluation so unused branches stay lazy.
        var constant = new Lazy<object?>(() => Read(default!));
        return _ => constant.Value;
    }

    /// <summary>Splits a value into fields.</summary>
    /// <param name="cache">Reusable matcher for consecutive rows.</param>
    /// <param name="input">Text input.</param>
    /// <param name="pattern">Delimiter pattern.</param>
    /// <param name="flags">Matching options.</param>
    /// <returns>Fields or null for null input or flags.</returns>
    /// <exception cref="FormatException">Unsupported option.</exception>
    private static object?[]? Split(SqlRegex cache, object? input, object? pattern, object? flags)
    {
        if (input is null || flags is null)
        {
            return null;
        }

        var text = SqlMath.Text(input)!;
        if (pattern is null)
        {
            return [text];
        }

        var (ignoreCase, literal) = Options(SqlMath.Text(flags)!);
        var expression = SqlMath.Text(pattern)!;
        var matcher = cache.Resolve(literal ? SqlRegexEscape.Escape(expression) : expression, ignoreCase);
        return Fields(text, matcher);
    }

    /// <summary>Finds delimiters and collects the fields.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="matcher">Parsed expression.</param>
    /// <returns>Fields.</returns>
    private static object?[] Fields(string text, SqlNamePattern matcher)
    {
        var result = new List<object?>();
        var start = 0;
        var offset = 0;
        while (offset <= text.Length && matcher.Find(text, offset) is { } match)
        {
            if (match.Start == match.End)
            {
                if (match.Start > start)
                {
                    result.Add(text[start..match.Start]);
                    start = match.Start;
                }

                if (match.Start == text.Length)
                {
                    return result.Count == 0 ? [text] : result.ToArray();
                }

                _ = Rune.DecodeFromUtf16(text.AsSpan(match.Start), out _, out var width);
                offset = match.Start + width;
            }
            else
            {
                result.Add(text[start..match.Start]);
                start = match.End;
                offset = match.End;
            }
        }

        result.Add(text[start..]);

        return result.ToArray();
    }

    /// <summary>Parses the supported matching options.</summary>
    /// <param name="flags">Option letters.</param>
    /// <returns>Case and literal modes.</returns>
    /// <exception cref="FormatException">Unsupported option.</exception>
    private static (bool IgnoreCase, bool Literal) Options(string flags)
    {
        var ignoreCase = false;
        var literal = false;
        foreach (var flag in flags)
        {
            switch (flag)
            {
                case 'c':
                {
                    ignoreCase = false;
                    break;
                }

                case 'i':
                {
                    ignoreCase = true;
                    break;
                }

                case 'l':
                {
                    literal = true;
                    break;
                }

                default: throw new FormatException("Unsupported regex option.");
            }
        }

        return (ignoreCase, literal);
    }

    /// <summary>Binds literal quoting.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Input expressions.</param>
    /// <returns>Bound reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    private static Func<T, object?> BindEscape<T>(List<Func<T, object?>> args)
    {
        if (args.Count != 1)
        {
            throw new FormatException("REGEXP_ESCAPE requires one argument.");
        }

        return row => args[0](row) is { } value ? SqlRegexEscape.Escape(SqlMath.Text(value)!) : null;
    }
}
