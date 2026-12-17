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

        return row =>
        {
            var values = new object?[args.Count];
            for (var index = 0; index < args.Count; index++)
            {
                values[index] = args[index](row);
            }

            return Evaluate(values);
        };
    }

    /// <summary>Evaluates one extraction.</summary>
    /// <param name="args">Values.</param>
    /// <returns>Capture list.</returns>
    /// <exception cref="FormatException">Invalid group or options.</exception>
    private static string?[]? Evaluate(object?[] args)
    {
        if (Array.Exists(args, static value => value is null))
        {
            return null;
        }

        var group = args.Length > MinimumArguments ? Convert.ToInt32(args[MinimumArguments], System.Globalization.CultureInfo.InvariantCulture) : 0;
        if (group is < 0 or > MaximumGroup)
        {
            throw new FormatException("Capture group must be between zero and nine.");
        }

        var pattern = SqlMath.Text(args[1])!;
        var ignoreCase = Options(args);
        var matcher = new SqlNamePattern(pattern, false, false, ignoreCase);
        var text = SqlMath.Text(args[0])!;
        var result = new List<string?>();
        var offset = 0;
        while (offset <= text.Length && matcher.Find(text, offset) is { } match)
        {
            if (group >= match.Captures.Length)
            {
                throw new FormatException("Capture group does not exist.");
            }

            result.Add(match.Captures[group]);
            offset = match.End > match.Start ? match.End : match.End + 1;
        }

        return result.ToArray();
    }

    /// <summary>Reads matching options.</summary>
    /// <param name="args">Arguments.</param>
    /// <returns>Case folding flag.</returns>
    /// <exception cref="FormatException">Unsupported options.</exception>
    private static bool Options(object?[] args)
    {
        var ignoreCase = false;
        foreach (var flag in args.Length == MaximumArguments ? SqlMath.Text(args[3])! : string.Empty)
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
