// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB.UI.Data;

/// <summary>Creates identifiers and literals for generated SQL.</summary>
internal static class SqlName
{
    /// <summary>Longest generated identifier, which fits every supported server.</summary>
    internal const int MaximumLength = 63;

    /// <summary>Common words that cannot be used as simple identifiers.</summary>
    private static readonly FrozenSet<string> Reserved = FrozenSet.Create(
        StringComparer.OrdinalIgnoreCase,
        [
            "all", "and", "as", "asc", "between", "by", "case", "cast", "check", "column", "constraint", "create", "cross", "default", "delete", "desc",
            "distinct", "drop", "else", "end", "except", "exists", "false", "filter", "for", "foreign", "from", "full", "group", "having", "in", "index", "inner",
            "insert", "intersect", "into", "is", "join", "key", "left", "like", "limit", "natural", "not", "null", "offset", "on", "or", "order", "outer", "over",
            "partition", "primary", "references", "returning", "right", "select", "set", "table", "then", "to", "true", "union", "unique", "update", "user",
            "using", "values", "view", "when", "where", "window", "with",
        ]);

    /// <summary>Converts any text to a portable unquoted identifier.</summary>
    /// <param name="text">File, sheet or column name.</param>
    /// <param name="fallback">Name used when no characters remain.</param>
    /// <returns>A simple identifier.</returns>
    internal static string Simple(string text, string fallback)
    {
        var trimmed = text.Trim();
        var name = string.Create(Math.Min(trimmed.Length, MaximumLength), trimmed, static (target, source) =>
        {
            for (var index = 0; index < target.Length; index++)
            {
                target[index] = char.IsAsciiLetterOrDigit(source[index]) ? source[index] : '_';
            }
        });
        if (name.AsSpan().Trim('_').IsEmpty)
        {
            return fallback;
        }

        return char.IsAsciiDigit(name[0]) || Reserved.Contains(name) ? $"_{name}" : name;
    }

    /// <summary>Converts names to distinct simple identifiers.</summary>
    /// <param name="names">Source names.</param>
    /// <returns>Identifiers in the same order.</returns>
    internal static string[] SimpleAll(IReadOnlyList<string> names)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new string[names.Count];
        for (var index = 0; index < result.Length; index++)
        {
            var name = Simple(names[index], $"column{index + 1}");
            var candidate = name;
            for (var suffix = 2; !used.Add(candidate); suffix++)
            {
                candidate = $"{name}_{suffix.ToString(CultureInfo.InvariantCulture)}";
            }

            result[index] = candidate;
        }

        return result;
    }

    /// <summary>Reports whether a name can be written without quotes.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>Whether it is a simple identifier.</returns>
    internal static bool IsSimple(string name) => Simple(name, string.Empty) == name;

    /// <summary>Quotes an identifier with doubled closing characters.</summary>
    /// <param name="name">Exact name.</param>
    /// <param name="opening">Opening quote.</param>
    /// <param name="closing">Closing quote.</param>
    /// <returns>The delimited name.</returns>
    internal static string Quote(string name, char opening, char closing) =>
        $"{opening}{name.Replace(closing.ToString(), $"{closing}{closing}", StringComparison.Ordinal)}{closing}";

    /// <summary>Quotes a text literal.</summary>
    /// <param name="text">Literal value.</param>
    /// <returns>The SQL literal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Literal(string text) => Quote(text, '\'', '\'');
}
