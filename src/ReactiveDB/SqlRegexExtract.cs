// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Extracts the first regular expression capture.</summary>
internal static class SqlRegexExtract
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
            throw new FormatException("regexp_extract requires two to four arguments.");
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
    /// <returns>Selected capture or named fields.</returns>
    /// <exception cref="FormatException">Invalid group or options.</exception>
    private static object? Evaluate(SqlRegex cache, object? input, object? expression, object? selection, object? flags)
    {
        if (input is null || expression is null || selection is null || flags is null)
        {
            return null;
        }

        var names = Names(selection);
        var group = names is null ? GroupIndex(selection) : 0;
        var pattern = SqlMath.Text(expression)!;
        var options = Options(SqlMath.Text(flags)!);
        var matcher = cache.Resolve(options.Literal ? SqlRegexEscape.Escape(pattern) : pattern, options.IgnoreCase);
        ValidateNames(names, matcher.GroupCount);

        var text = SqlMath.Text(input)!;
        var match = matcher.Find(text, 0);
        return names is null ? Capture(match, group) : Fields(names, match);
    }

    /// <summary>Reads an optional scalar capture.</summary>
    /// <param name="match">First match.</param>
    /// <param name="group">Capture index.</param>
    /// <returns>Capture or empty string.</returns>
    private static string Capture((int Start, int End, string[] Captures)? match, int group) =>
        match is { } found && group < found.Captures.Length ? found.Captures[group] ?? string.Empty : string.Empty;

    /// <summary>Checks the requested capture count.</summary>
    /// <param name="names">Requested names.</param>
    /// <param name="count">Available captures.</param>
    /// <exception cref="FormatException">Too many names.</exception>
    private static void ValidateNames(List<object?>? names, int count)
    {
        if (names is not null && names.Count > count)
        {
            throw new FormatException("Not enough capture groups for names.");
        }
    }

    /// <summary>Reads an optional capture name list.</summary>
    /// <param name="selection">Group index or names.</param>
    /// <returns>Names or null for scalar selection.</returns>
    private static List<object?>? Names(object selection)
    {
        if (selection is not System.Collections.IEnumerable sequence || selection is string)
        {
            return null;
        }

        var names = new List<object?>();
        foreach (var name in sequence)
        {
            names.Add(name);
        }

        return names;
    }

    /// <summary>Builds named capture fields.</summary>
    /// <param name="names">Field names.</param>
    /// <param name="match">First match.</param>
    /// <returns>Read-only named fields.</returns>
    /// <exception cref="FormatException">Invalid names or group count.</exception>
    private static System.Collections.ObjectModel.ReadOnlyDictionary<string, object?> Fields(List<object?> names, (int Start, int End, string[] Captures)? match)
    {
        var fields = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Count; index++)
        {
            if (names[index] is not string key || key.Length == 0 || fields.ContainsKey(key))
            {
                throw new FormatException("Capture names must be nonempty and unique.");
            }

            fields.Add(key, match is { } capture ? capture.Captures[index + 1] ?? string.Empty : string.Empty);
        }

        return new(fields);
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
    private static (bool IgnoreCase, bool Literal) Options(string flags)
    {
        var ignoreCase = false;
        var literal = false;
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

                default:
                    throw new FormatException("Unsupported regex option.");
            }
        }

        return (ignoreCase, literal);
    }
}
