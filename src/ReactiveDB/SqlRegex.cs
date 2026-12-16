// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Executes bounded managed pattern searches.</summary>
internal static class SqlRegex
{
    /// <summary>Binds match and whole-match predicates.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Reader or null for unrelated names.</returns>
    /// <exception cref="FormatException">Invalid arity or option.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("REGEXP_MATCHES" or "REGEXP_FULL_MATCH"))
        {
            return null;
        }

        const int maximum = 3;
        if (args.Count < 2 || args.Count > maximum)
        {
            throw new FormatException("Regex predicates require text, pattern and optional flags.");
        }

        var whole = name == "REGEXP_FULL_MATCH";
        return row => Evaluate(args[0](row), args[1](row), args.Count == maximum ? args[2](row) : string.Empty, whole);
    }

    /// <summary>Evaluates one bounded match.</summary>
    /// <param name="input">Text.</param>
    /// <param name="pattern">Pattern.</param>
    /// <param name="flags">Matching options.</param>
    /// <param name="whole">Require entire input.</param>
    /// <returns>SQL Boolean or null.</returns>
    /// <exception cref="FormatException">Unsupported option.</exception>
    private static object? Evaluate(object? input, object? pattern, object? flags, bool whole)
    {
        if (input is null || pattern is null || flags is null)
        {
            return null;
        }

        var text = SqlMath.Text(input)!;
        var expression = SqlMath.Text(pattern)!;
        var literal = false;
        var ignoreCase = false;
        foreach (var flag in SqlMath.Text(flags)!)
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

                default:
                    throw new FormatException("Unsupported regex option.");
            }
        }

        if (literal)
        {
            var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return SqlComparison.Box(whole ? string.Equals(text, expression, comparison) : text.Contains(expression, comparison));
        }

        return SqlComparison.Box(new SqlNamePattern(expression, whole, false, ignoreCase).Match(text) is not null);
    }
}
