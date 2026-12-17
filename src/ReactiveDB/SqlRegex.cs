// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Executes bounded managed pattern searches.</summary>
/// <param name="whole">Require entire input.</param>
internal sealed class SqlRegex(bool whole)
{
    /// <summary>Most recently parsed expression for this binding.</summary>
    private SqlNamePattern? _pattern;

    /// <summary>Binds match and whole-match predicates.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Reader or null for unrelated names.</returns>
    /// <exception cref="FormatException">Invalid arity or option.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "REGEXP_EXTRACT")
        {
            return SqlRegexExtract.Bind(args);
        }

        if (name == "REGEXP_EXTRACT_ALL")
        {
            return SqlRegexAll.Bind(args);
        }

        if (name is not ("REGEXP_MATCHES" or "REGEXP_FULL_MATCH"))
        {
            return null;
        }

        const int maximum = 3;
        if (args.Count < 2 || args.Count > maximum)
        {
            throw new FormatException("Regex predicates require text, pattern and optional flags.");
        }

        var matcher = new SqlRegex(name == "REGEXP_FULL_MATCH");
        return row => matcher.Evaluate(args[0](row), args[1](row), args.Count == maximum ? args[2](row) : string.Empty);
    }

    /// <summary>Parses ordered predicate options.</summary>
    /// <param name="flags">Option text.</param>
    /// <returns>Literal, case and newline modes.</returns>
    /// <exception cref="FormatException">Unsupported option.</exception>
    internal static (bool Literal, bool IgnoreCase, bool DotNewline) ParseFlags(string flags)
    {
        var dotNewline = false;
        var literal = false;
        var ignoreCase = false;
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

                case 's':
                {
                    dotNewline = true;
                    break;
                }

                case 'm' or 'n' or 'p':
                {
                    dotNewline = false;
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

        return (literal, ignoreCase, dotNewline);
    }

    /// <summary>Reuses the last parsed pattern when consecutive rows match.</summary>
    /// <param name="expression">Pattern text.</param>
    /// <param name="ignoreCase">Ignore character case.</param>
    /// <param name="dotNewline">Allow dots to consume newlines.</param>
    /// <returns>Parsed pattern.</returns>
    internal SqlNamePattern Resolve(string expression, bool ignoreCase, bool dotNewline = false)
    {
        var parsed = Volatile.Read(ref _pattern);
        if (parsed is null || !parsed.MatchesPattern(expression, ignoreCase, dotNewline))
        {
            parsed = new(expression, whole, false, ignoreCase, dotNewline);
            Volatile.Write(ref _pattern, parsed);
        }

        return parsed;
    }

    /// <summary>Evaluates one bounded match.</summary>
    /// <param name="input">Text.</param>
    /// <param name="pattern">Pattern.</param>
    /// <param name="flags">Matching options.</param>
    /// <returns>SQL Boolean or null.</returns>
    /// <exception cref="FormatException">Unsupported option.</exception>
    private object? Evaluate(object? input, object? pattern, object? flags)
    {
        if (input is null || pattern is null || flags is null)
        {
            return null;
        }

        var text = SqlMath.Text(input)!;
        var expression = SqlMath.Text(pattern)!;
        var (literal, ignoreCase, dotNewline) = ParseFlags(SqlMath.Text(flags)!);

        if (literal)
        {
            var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            return SqlComparison.Box(whole ? string.Equals(text, expression, comparison) : text.Contains(expression, comparison));
        }

        return SqlComparison.Box(Resolve(expression, ignoreCase, dotNewline).Match(text) is not null);
    }
}
