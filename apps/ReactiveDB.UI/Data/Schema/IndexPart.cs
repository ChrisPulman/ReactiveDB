// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>One part of an index: a column or expression and its direction.</summary>
/// <param name="Expression">Column name or expression.</param>
/// <param name="Direction">Direction and position of missing values, starting with a space, or an empty string for the default.</param>
internal readonly record struct IndexPart(string Expression, string Direction)
{
    /// <summary>Default direction.</summary>
    private const string Ascending = " ASC";

    /// <summary>Endings that describe a direction.</summary>
    private static readonly string[] Endings = [" NULLS FIRST", " NULLS LAST", " DESC", Ascending];

    /// <inheritdoc/>
    public override string ToString() => Expression + Direction;

    /// <summary>Reads the columns that an index holds only to answer queries, which the model does not list.</summary>
    /// <param name="definition">CREATE INDEX statement, or null.</param>
    /// <returns>The clause, starting with a space, or an empty string.</returns>
    internal static string Included(string? definition)
    {
        var tokens = new SqlTokens(definition);
        while (tokens.MoveNext())
        {
            if (tokens.Depth != 0 || !tokens.Is("INCLUDE"))
            {
                continue;
            }

            var end = definition!.IndexOf(')', tokens.End);
            return end < 0 ? string.Empty : $" {definition[tokens.Start..(end + 1)]}";
        }

        return string.Empty;
    }

    /// <summary>Separates the direction from an index part.</summary>
    /// <param name="part">Column name or expression, optionally with a direction.</param>
    /// <returns>The separated part.</returns>
    internal static IndexPart Parse(string part)
    {
        var expression = part.Trim();
        var direction = string.Empty;
        foreach (var ending in Endings)
        {
            if (!expression.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            expression = expression[..^ending.Length].TrimEnd();
            direction = ending == Ascending ? direction : ending + direction;
        }

        return new(expression, direction);
    }
}
