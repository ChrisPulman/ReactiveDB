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
/// <param name="Policy">Text comparison policy, which can belong to an enclosing query.</param>
internal readonly record struct SqlOrder(string Name, bool Descending, bool NullsFirst, SqlTextPolicy Policy = default)
{
    /// <summary>Markers that can require a scalar ordering reader.</summary>
    internal static readonly System.Buffers.SearchValues<char> ExpressionMarkers = System.Buffers.SearchValues.Create("(-+*/%<");

    /// <summary>Grammar for a single sort specification.</summary>
    private static readonly Regex Term = new(
        """\A(?<name>"(?:[^"]|"")*"|\w+(?:\.\w+|\s*\(.*\))?|(?<math>.+?(?:[-+*/%]|<=>).+?))(?:\s+COLLATE\s+(?<collation>\w+(?:\.\w+)*))?(?:\s+(?<direction>ASC|DESC))?(?:\s+NULLS\s+(?<placement>FIRST|LAST))?\z""",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | RegexOptions.Singleline);

    /// <summary>Gets the optional text comparison policy.</summary>
    internal SqlCollation? Collation => Policy.Current;

    /// <summary>Resolves projection positions and expands ALL in output order.</summary>
    /// <param name="clause">Ordering clause body.</param>
    /// <param name="projection">Output column names.</param>
    /// <param name="arithmetic">Whether this scope binds arithmetic readers.</param>
    /// <returns>Ordered keys.</returns>
    /// <exception cref="FormatException">Malformed or out-of-range ordering term.</exception>
    internal static SqlOrder[] Bind(string clause, string[] projection, bool arithmetic = false)
    {
        if (clause.Length == 0)
        {
            return [];
        }

        var parts = SqlGrammar.Split(clause);
        var keys = new SqlOrder[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            var term = ParseTerm(parts[index], arithmetic);
            var name = term.Groups["name"].Value;
            var descending = term.Groups["direction"].Value.Equals("DESC", StringComparison.OrdinalIgnoreCase);
            var first = term.Groups["placement"].Value.Equals("FIRST", StringComparison.OrdinalIgnoreCase);
            var collation = term.Groups["collation"];
            if (name.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length != 1 || collation.Success)
                {
                    throw new FormatException("ORDER BY ALL must stand alone.");
                }

                return Array.ConvertAll(projection, column => new SqlOrder(column, descending, first));
            }

            keys[index] = new(term.Groups["math"].Success ? name : ResolveName(name, projection), descending, first, collation.Success ? new(SqlCollation.Parse(collation.Value)) : default);
        }

        return keys;
    }

    /// <summary>Validates the ordering required for boundary peers.</summary>
    /// <param name="statement">SELECT syntax.</param>
    /// <param name="order">Bound ordering.</param>
    /// <returns>Whether peers are requested.</returns>
    /// <exception cref="FormatException">Ordering is absent.</exception>
    internal static bool WithTies(Match statement, SqlOrder[] order)
    {
        var ties = statement.Groups["fetchmode"].Value.StartsWith("WITH", StringComparison.OrdinalIgnoreCase);
        if (ties && order.Length == 0)
        {
            throw new FormatException("WITH TIES requires ORDER BY.");
        }

        return ties;
    }

    /// <summary>Tests completed output keys without internal row positions.</summary>
    /// <param name="order">Ordering keys.</param>
    /// <param name="left">First output.</param>
    /// <param name="right">Second output.</param>
    /// <returns>Whether all keys compare equal.</returns>
    internal static bool Peers(SqlOrder[] order, IReadOnlyDictionary<string, object?> left, IReadOnlyDictionary<string, object?> right)
    {
        foreach (var key in order)
        {
            if (key.Compare(left[key.Name], right[key.Name]) != 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Retains the requested sorted page and its boundary peers.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="rows">Sorted source rows.</param>
    /// <param name="values">Cached ordering values.</param>
    /// <param name="order">Ordering keys.</param>
    /// <param name="offset">Skipped count.</param>
    /// <param name="limit">Requested count.</param>
    /// <param name="ties">Whether to retain peers.</param>
    internal static void TrimPeers<T>(List<(T Row, int Slot, long Position)> rows, List<object?> values, SqlOrder[] order, int offset, int limit, bool ties)
    {
        if (!ties || (long)offset + limit >= rows.Count)
        {
            return;
        }

        var end = offset + limit;
        while (end < rows.Count && Equal(rows[end - 1].Slot, rows[end].Slot))
        {
            end++;
        }

        rows.RemoveRange(end, rows.Count - end);

        bool Equal(int left, int right)
        {
            for (var index = 0; index < order.Length; index++)
            {
                if (order[index].Compare(values[left + index], values[right + index]) != 0)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Resolves an explicit sort policy against the selected expression's policy.</summary>
    /// <param name="policy">Policy of the bound sort expression.</param>
    /// <returns>The bound sort term.</returns>
    internal SqlOrder WithCollation(SqlTextPolicy policy) => policy.IsDefined ? this with { Policy = SqlTextPolicy.Combine(Policy, policy) } : this;

    /// <summary>Validates a key before passing it to a sort routine.</summary>
    /// <param name="value">Computed key.</param>
    /// <returns>Unchanged value.</returns>
    /// <exception cref="FormatException">A collated sort receives a non-text value.</exception>
    internal object? Validate(object? value) =>
        Collation is not null && value is not (null or string) ? throw SqlTextPolicy.NotText(value) : value;

    /// <summary>Applies direction and null placement independently.</summary>
    /// <param name="first">First key.</param>
    /// <param name="second">Second key.</param>
    /// <returns>Relative ordering.</returns>
    internal int Compare(object? first, object? second)
    {
        var reverse = first is null || second is null ? NullsFirst : Descending;
        return reverse ? CompareAscending(left: second, right: first) : CompareAscending(left: first, right: second);
    }

    /// <summary>Validates a term in its binding scope.</summary>
    /// <param name="text">One ordering term.</param>
    /// <param name="arithmetic">Whether arithmetic readers are available.</param>
    /// <returns>Matched ordering syntax.</returns>
    /// <exception cref="FormatException">Invalid term.</exception>
    private static Match ParseTerm(string text, bool arithmetic)
    {
        var term = Term.Match(text);
        if (!term.Success || (term.Groups["math"].Success && !arithmetic))
        {
            throw new FormatException("Invalid ORDER BY term.");
        }

        return term;
    }

    /// <summary>Resolves an ORDER BY ordinal against the select list.</summary>
    /// <param name="name">Source key or ordinal.</param>
    /// <param name="projection">Output labels in order.</param>
    /// <returns>Bound name.</returns>
    /// <exception cref="FormatException">The ordinal is not projected.</exception>
    private static string ResolveName(string name, string[] projection)
    {
        if (!char.IsAsciiDigit(name[0]))
        {
            return SqlIdentifier.Decode(name);
        }

        if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal) || ordinal < 1 || ordinal > projection.Length)
        {
            throw new FormatException("ORDER BY position must refer to a projected column.");
        }

        return projection[ordinal - 1];
    }

    /// <summary>Compares values using the bound text policy or the ordinary SQL comparison.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>Ascending ordering.</returns>
    /// <exception cref="FormatException">A collated sort receives a non-text value.</exception>
    private int CompareAscending(object? left, object? right)
    {
        if (Collation is not { } policy || left is null || right is null)
        {
            return SqlComparison.Compare(left, right);
        }

        return left is string a && right is string b ? policy.Compare(a, b) : throw SqlTextPolicy.NotText(left is string ? right : left);
    }
}
