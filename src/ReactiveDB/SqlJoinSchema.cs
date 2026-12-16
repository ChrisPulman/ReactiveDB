// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Tracks column ownership for join predicates and visible projections.</summary>
internal sealed class SqlJoinSchema
{
    /// <summary>Equality between two source columns.</summary>
    private static readonly Regex Equality = new(
        @"\A(?:(?<a>\w+)\.)?(?<x>\w+)\s*(?:=|(?<safe>IS\s+NOT\s+DISTINCT\s+FROM)\s+)\s*(?:(?<b>\w+)\.)?(?<y>\w+)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Left binding name.</summary>
    private readonly string _left;

    /// <summary>Right binding name.</summary>
    private readonly string _right;

    /// <summary>Initializes a new instance of the <see cref="SqlJoinSchema"/> class.</summary>
    /// <param name="statement">Parsed query.</param>
    /// <param name="left">Left output names.</param>
    /// <param name="right">Right output names.</param>
    /// <param name="shared">Keys coalesced by USING or NATURAL.</param>
    /// <exception cref="ArgumentException">Duplicate source or unknown shared key.</exception>
    internal SqlJoinSchema(Match statement, string[] left, string[] right, string[] shared)
    {
        _left = SqlProjection.Source(statement, false);
        _right = SqlProjection.Source(statement, true);
        if (_left.Equals(_right, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Give each join input a distinct alias.", nameof(statement));
        }

        var columns = new Dictionary<string, Func<SqlJoinPair, object?>>(left.Length + right.Length, StringComparer.OrdinalIgnoreCase);
        var names = new List<string>(left.Length + right.Length);
        foreach (var name in left)
        {
            var qualified = $"{_left}.{name}";
            Func<SqlJoinPair, object?> read = pair => pair.Left?[name];
            columns.Add(qualified, read);
            columns.Add(name, read);
            names.Add(Array.Exists(shared, key => name.Equals(key, StringComparison.OrdinalIgnoreCase)) ? name : qualified);
        }

        foreach (var name in right)
        {
            var qualified = $"{_right}.{name}";
            Func<SqlJoinPair, object?> read = pair => pair.Right?[name];
            columns.Add(qualified, read);
            if (Array.Exists(shared, key => name.Equals(key, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (!columns.TryAdd(name, read))
            {
                _ = columns.Remove(name);
            }

            names.Add(qualified);
        }

        foreach (var key in shared)
        {
            if (!columns.ContainsKey(key) || !columns.ContainsKey($"{_right}.{key}"))
            {
                throw new ArgumentException("USING requires a column present on both sides.", nameof(statement));
            }

            columns[key] = pair => (pair.Left ?? pair.Right!)[key];
        }

        Columns = columns;
        Visible = [.. names];
    }

    /// <summary>Gets the full predicate scope.</summary>
    internal Dictionary<string, Func<SqlJoinPair, object?>> Columns { get; }

    /// <summary>Gets the wildcard projection.</summary>
    internal string[] Visible { get; }

    /// <summary>Finds common columns or validates an explicit key list.</summary>
    /// <param name="statement">Parsed join.</param>
    /// <param name="left">Left names.</param>
    /// <param name="right">Right names.</param>
    /// <returns>Keys in declaration order.</returns>
    /// <exception cref="FormatException">Missing or conflicting join constraints.</exception>
    internal static string[] Shared(Match statement, string[] left, string[] right)
    {
        var natural = statement.Groups["natural"].Success;
        var cross = statement.Groups["kind"].Value.Equals("CROSS", StringComparison.OrdinalIgnoreCase);
        var key = statement.Groups["key"].Value;
        var constrained = key.Length != 0 || statement.Groups["condition"].Success;
        if ((natural || cross) == constrained || (natural && cross))
        {
            throw new FormatException("Expected exactly one of ON, USING, NATURAL or CROSS.");
        }

        if (natural)
        {
            var available = new HashSet<string>(right, StringComparer.OrdinalIgnoreCase);
            var common = Array.FindAll(left, available.Contains);
            return common.Length != 0 ? common : throw new FormatException("NATURAL JOIN requires a common column.");
        }

        var names = key.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (names.Length > 1 && new HashSet<string>(names, StringComparer.OrdinalIgnoreCase).Count != names.Length)
        {
            throw new FormatException("Repeated USING column.");
        }

        return names;
    }

    /// <summary>Restricts semi and anti projections to the left input.</summary>
    /// <param name="names">Left schema.</param>
    /// <returns>Left-only bindings.</returns>
    internal Dictionary<string, Func<SqlJoinPair, object?>> LeftOnly(string[] names)
    {
        var columns = new Dictionary<string, Func<SqlJoinPair, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            var qualified = $"{_left}.{name}";
            var read = Columns[qualified];
            columns[name] = read;
            columns[qualified] = read;
        }

        return columns;
    }

    /// <summary>Recognizes a direct equality between distinct sides in either operand order.</summary>
    /// <param name="condition">ON expression.</param>
    /// <returns>Column names in source order or null for a general predicate.</returns>
    internal (string Left, string Right, bool NullSafe)? Keys(string condition)
    {
        var match = Equality.Match(condition);
        if (!match.Success)
        {
            return null;
        }

        var safe = match.Groups["safe"].Success;
        var x = match.Groups["x"].Value;
        var y = match.Groups["y"].Value;
        var first = Owner(match.Groups["a"].Value, x);
        var second = Owner(match.Groups["b"].Value, y);
        if (first.Equals(_left, StringComparison.OrdinalIgnoreCase) && second.Equals(_right, StringComparison.OrdinalIgnoreCase))
        {
            return (x, y, safe);
        }

        return first.Equals(_right, StringComparison.OrdinalIgnoreCase) && second.Equals(_left, StringComparison.OrdinalIgnoreCase) ? (y, x, safe) : null;
    }

    /// <summary>Resolves unambiguous unqualified key references after predicate validation.</summary>
    /// <param name="source">Optional qualifier.</param>
    /// <param name="name">Column token.</param>
    /// <returns>Source name, or an empty string for a literal.</returns>
    private string Owner(string source, string name)
    {
        if (source.Length != 0 || !Columns.ContainsKey(name))
        {
            return source;
        }

        return Columns.ContainsKey($"{_left}.{name}") ? _left : _right;
    }
}
