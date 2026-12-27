// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Filters schema labels at binding time.</summary>
internal static class SqlColumnPattern
{
    /// <summary>Pattern clause after a star.</summary>
    private static readonly Regex Operator = new(
        @"\A(?<not>NOT\s+)?(?<mode>ILIKE|LIKE|GLOB|SIMILAR\s+TO)\s+(?<pattern>'(?:[^']|'')*')\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Removes columns excluded by a star pattern.</summary>
    /// <param name="fields">Available fields.</param>
    /// <param name="text">Pattern clause.</param>
    /// <exception cref="FormatException">Unknown modifier.</exception>
    internal static void Filter(List<SqlField> fields, string text)
    {
        var match = Operator.Match(text);
        if (!match.Success)
        {
            throw new FormatException("Expected a wildcard modifier or column pattern.");
        }

        var negate = match.Groups["not"].Success;
        var mode = match.Groups["mode"].Value.ToUpperInvariant();
        var pattern = (string)SqlConstants.ConvertLiteral(match.Groups["pattern"].ValueSpan)!;
        if (mode is "LIKE" or "ILIKE")
        {
            _ = fields.RemoveAll(field => SqlLike.Match(field.Label, pattern, string.Empty, mode == "ILIKE") == negate);
            return;
        }

        Apply(fields, new(pattern, true, mode == "GLOB"), negate);
    }

    /// <summary>Compacts matches in source order while retaining captures.</summary>
    /// <param name="fields">Visible columns.</param>
    /// <param name="matcher">Column name matcher.</param>
    /// <param name="negate">Whether to invert the filter.</param>
    internal static void Apply(List<SqlField> fields, SqlNamePattern matcher, bool negate)
    {
        var count = 0;
        foreach (ref readonly var field in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(fields))
        {
            var captures = matcher.Match(field.Label);
            if ((captures is null) != negate)
            {
                continue;
            }

            fields[count] = field with { Capture = captures };
            count++;
        }

        fields.RemoveRange(count, fields.Count - count);
    }
}
