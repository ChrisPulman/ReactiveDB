// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Plans conservative flat physical column selections.</summary>
public static partial class Parquet
{
    /// <summary>Selects flat physical columns without interpreting logical annotations.</summary>
    /// <param name="names">Physical columns in ordinal order.</param>
    /// <param name="sql">Bound SQL.</param>
    /// <returns>Selected ordinals, or null when all columns are required.</returns>
    internal static int[]? PlanFlatProjection(IReadOnlyList<string> names, string sql)
    {
        if (!SupportsExpressionProjection(sql))
        {
            return null;
        }

        foreach (var name in names)
        {
            if (!SimpleProjectionName(name))
            {
                return null;
            }
        }

        var selected = new SortedSet<int>();
        var tokens = ProjectionDependencyTokens.Matches(sql);
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var name = token.Value;
            if (name[0] == '\'')
            {
                continue;
            }

            if (name.StartsWith("input.", StringComparison.OrdinalIgnoreCase))
            {
                name = name["input.".Length..];
            }

            if (!CollectFlatDependency(names, selected, name) && name.Contains('.', StringComparison.Ordinal))
            {
                return null;
            }
        }

        if (selected.Count == 0)
        {
            return null;
        }

        var ordinals = new int[selected.Count];
        selected.CopyTo(ordinals);
        return ordinals;
    }

    /// <summary>Retains all case-insensitive matches so binding still diagnoses collisions.</summary>
    /// <param name="names">Physical names.</param>
    /// <param name="selected">Retained ordinals.</param>
    /// <param name="name">Referenced field.</param>
    /// <returns>Whether a physical field matched.</returns>
    private static bool CollectFlatDependency(IReadOnlyList<string> names, SortedSet<int> selected, string name)
    {
        var matched = false;
        for (var ordinal = 0; ordinal < names.Count; ordinal++)
        {
            if (!names[ordinal].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _ = selected.Add(ordinal);
            matched = true;
        }

        return matched;
    }

    /// <summary>Restricts physical names to the identifier syntax recognized by dependency tokens.</summary>
    /// <param name="name">Physical name.</param>
    /// <returns>Whether the entire name is one supported identifier.</returns>
    private static bool SimpleProjectionName(string name)
    {
        if (name.Length == 0 || (!char.IsAsciiLetter(name[0]) && name[0] != '_'))
        {
            return false;
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                return false;
            }
        }

        return true;
    }
}
