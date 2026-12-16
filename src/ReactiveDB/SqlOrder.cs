// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>One resolved ORDER BY key.</summary>
/// <param name="Name">Bound column or output alias.</param>
/// <param name="Descending">Reverse non-null values.</param>
/// <param name="NullsFirst">Place null values before non-null values.</param>
internal readonly record struct SqlOrder(string Name, bool Descending, bool NullsFirst)
{
    /// <summary>Grammar for a single sort specification.</summary>
    private static readonly Regex Term = new(
        @"\A(?<name>\w+(?:\.\w+)?)(?:\s+(?<direction>ASC|DESC))?(?:\s+NULLS\s+(?<placement>FIRST|LAST))?\z",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking | RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    /// <summary>Resolves projection positions and expands ALL in output order.</summary>
    /// <param name="clause">Ordering clause body.</param>
    /// <param name="projection">Output column names.</param>
    /// <returns>Ordered keys.</returns>
    /// <exception cref="FormatException">Malformed or out-of-range ordering term.</exception>
    internal static SqlOrder[] Bind(string clause, string[] projection)
    {
        if (clause.Length == 0)
        {
            return [];
        }

        var parts = clause.Split(',', StringSplitOptions.TrimEntries);
        var keys = new SqlOrder[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            var term = Term.Match(parts[index]);
            if (!term.Success)
            {
                throw new FormatException("Invalid ORDER BY term.");
            }

            var name = term.Groups["name"].Value;
            var descending = term.Groups["direction"].Value.Equals("DESC", StringComparison.OrdinalIgnoreCase);
            var first = term.Groups["placement"].Value.Equals("FIRST", StringComparison.OrdinalIgnoreCase);
            if (name.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length != 1)
                {
                    throw new FormatException("ORDER BY ALL must stand alone.");
                }

                return Array.ConvertAll(projection, column => new SqlOrder(column, descending, first));
            }

            if (char.IsAsciiDigit(name[0]))
            {
                if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal) || ordinal < 1 || ordinal > projection.Length)
                {
                    throw new FormatException("ORDER BY position must refer to a projected column.");
                }

                name = projection[ordinal - 1];
            }

            keys[index] = new(name, descending, first);
        }

        return keys;
    }

    /// <summary>Applies direction and null placement independently.</summary>
    /// <param name="first">First key.</param>
    /// <param name="second">Second key.</param>
    /// <returns>Relative ordering.</returns>
    internal int Compare(object? first, object? second)
    {
        var reverse = first is null || second is null ? NullsFirst : Descending;
        return reverse ? SqlComparison.Compare(second, first) : SqlComparison.Compare(first, second);
    }
}
