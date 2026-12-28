// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Extracts non-overlapping regular expression captures.</summary>
internal static class SqlRegexAll
{
    /// <summary>Required arguments.</summary>
    private const int MinimumArguments = 2;

    /// <summary>Maximum arguments.</summary>
    private const int MaximumArguments = 4;

    /// <summary>Largest group index.</summary>
    private const int MaximumGroup = 9;

    /// <summary>Binds extraction over scalar rows.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="args">Arguments.</param>
    /// <returns>Extraction reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count is < MinimumArguments or > MaximumArguments)
        {
            throw new FormatException("regexp_extract_all requires two to four arguments.");
        }

        var cache = new SqlRegex(false);
        return row => Evaluate(
            cache,
            args[0](row),
            args[1](row),
            args.Count > MinimumArguments ? args[MinimumArguments](row) : 0,
            args.Count == MaximumArguments ? args[^1](row) : string.Empty);
    }

    /// <summary>Evaluates one extraction.</summary>
    /// <param name="cache">Last compiled pattern for this expression.</param>
    /// <param name="input">Text to search.</param>
    /// <param name="expression">Search pattern.</param>
    /// <param name="selection">Capture number.</param>
    /// <param name="flags">Match options.</param>
    /// <returns>Capture list.</returns>
    /// <exception cref="FormatException">Invalid group or options.</exception>
    private static System.Collections.ObjectModel.ReadOnlyCollection<object?>? Evaluate(SqlRegex cache, object? input, object? expression, object? selection, object? flags)
    {
        if (input is null || expression is null || selection is null || flags is null)
        {
            return null;
        }

        var group = GroupIndex(selection);
        var pattern = SqlMath.Text(expression)!;
        var ignoreCase = Options(SqlMath.Text(flags)!);
        var matcher = cache.Resolve(pattern, ignoreCase);
        var text = SqlMath.Text(input)!;
        var result = new List<object?>();
        var offset = 0;
        while (offset <= text.Length && matcher.Find(text, offset) is { } match)
        {
            if (group >= match.Captures.Length)
            {
                throw new FormatException("Capture group does not exist.");
            }

            result.Add(match.Captures[group]);
            offset = match.End > match.Start ? match.End : SqlCharacter.Next(text, match.End);
        }

        return result.AsReadOnly();
    }

    /// <summary>Validates capture selection.</summary>
    /// <param name="selection">Capture index.</param>
    /// <returns>Index in the supported range.</returns>
    /// <exception cref="FormatException">Invalid capture index.</exception>
    private static int GroupIndex(object selection)
    {
        var group = Convert.ToInt32(selection, System.Globalization.CultureInfo.InvariantCulture);
        return group is < 0 or > MaximumGroup ? throw new FormatException("Capture group must be between zero and nine.") : group;
    }

    /// <summary>Reads matching options.</summary>
    /// <param name="flags">Flags.</param>
    /// <returns>Case folding flag.</returns>
    /// <exception cref="FormatException">Unsupported options.</exception>
    private static bool Options(string flags)
    {
        var ignoreCase = false;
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

                default:
                    throw new FormatException("Unsupported regex option.");
            }
        }

        return ignoreCase;
    }
}
