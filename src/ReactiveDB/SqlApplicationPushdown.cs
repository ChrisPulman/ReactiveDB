// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Derives conservative advisory scan hints from a selection.</summary>
internal static class SqlApplicationPushdown
{
    /// <summary>A simple projected column with an optional source qualifier and output alias.</summary>
    private static readonly Regex Projection = new(
        @"\A\s*(?:(?<source>[A-Za-z_][A-Za-z0-9_]*)\.)?(?<field>[A-Za-z_][A-Za-z0-9_]*)(?:\s+AS\s+[A-Za-z_][A-Za-z0-9_]*)?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>One complete simple conjunct, including its trailing separator.</summary>
    private static readonly Regex Conjunct = new(
        @"\A\s*(?:(?<source>[A-Za-z_][A-Za-z0-9_]*)\.)?(?<field>[A-Za-z_][A-Za-z0-9_]*)\s*(?:<=|>=|<>|!=|=|<|>)\s*(?:[+-]?\d+|'(?:[^']|'')*')(?:\s+AND\s+|\s*\z)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Clauses requiring the complete source and residual evaluation.</summary>
    private static readonly string[] ComplexGroups =
        ["right", "unique", "column", "ordinality", "leftSample", "sample", "group", "having", "windows", "qualify", "order", "offset", "fetch"];

    /// <summary>Builds hints without changing the residual query applied by the engine.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="function">Registered table function.</param>
    /// <param name="arguments">Validated function arguments.</param>
    /// <returns>A scan with safe hints and schema ordinals in ascending order.</returns>
    internal static ApplicationTableScan Plan(Match statement, ApplicationTableFunction function, object?[] arguments)
    {
        var all = new int[function.Columns.Count];
        for (var index = 0; index < all.Length; index++)
        {
            all[index] = index;
        }

        if (!function.EnablePushdown || Complex(statement))
        {
            return new(arguments, all, [], null, function.EstimatedRows);
        }

        var filter = statement.Groups["filter"].Value;
        var filters = SqlApplicationFilters.Parse(filter, function.Columns);
        var used = new bool[function.Columns.Count];
        if (!SelectColumns(statement, function.Columns, used) || !FilterColumns(filter, statement, function.Columns, used))
        {
            return new(arguments, all, filters, null, function.EstimatedRows);
        }

        var projection = new List<int>();
        for (var index = 0; index < used.Length; index++)
        {
            if (used[index])
            {
                projection.Add(index);
            }
        }

        var limitText = statement.Groups["limit"].Value;
        int? limit = filter.Length == 0 && int.TryParse(limitText, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : null;
        return new(arguments, [.. projection], filters, limit, function.EstimatedRows);
    }

    /// <summary>Includes fields used by a simple select list.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="columns">Declared source schema.</param>
    /// <param name="used">Selected ordinals.</param>
    /// <returns>Whether every projection is understood.</returns>
    private static bool SelectColumns(Match statement, IReadOnlyList<ApplicationTableColumn> columns, bool[] used)
    {
        var select = statement.Groups["select"].Value.Trim();
        if (select == "*")
        {
            Array.Fill(used, true);
            return true;
        }

        foreach (var item in select.Split(',', StringSplitOptions.TrimEntries))
        {
            if (!Include(Projection.Match(item), statement, columns, used))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Includes every field in a fully understood simple filter.</summary>
    /// <param name="filter">Residual predicate.</param>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="columns">Declared source schema.</param>
    /// <param name="used">Selected ordinals.</param>
    /// <returns>Whether all filter dependencies are understood.</returns>
    private static bool FilterColumns(string filter, Match statement, IReadOnlyList<ApplicationTableColumn> columns, bool[] used)
    {
        var rest = filter;
        while (rest.Length != 0)
        {
            var match = Conjunct.Match(rest);
            if (!Include(match, statement, columns, used))
            {
                return false;
            }

            rest = rest[match.Length..];
        }

        return true;
    }

    /// <summary>Rejects query shapes whose extra dependencies or cardinality are not represented by hints.</summary>
    /// <param name="statement">Parsed selection.</param>
    /// <returns>Whether all hints must be disabled.</returns>
    private static bool Complex(Match statement)
    {
        foreach (var name in ComplexGroups)
        {
            if (statement.Groups[name].Success)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds a matched unambiguous source field.</summary>
    /// <param name="match">Simple expression match.</param>
    /// <param name="statement">Current selection.</param>
    /// <param name="columns">Source schema.</param>
    /// <param name="used">Selected ordinals.</param>
    /// <returns>Whether the field is safely understood.</returns>
    private static bool Include(Match match, Match statement, IReadOnlyList<ApplicationTableColumn> columns, bool[] used)
    {
        if (!match.Success || (match.Groups["source"].Success
            && !match.Groups["source"].Value.Equals(SqlProjection.Source(statement, false), StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var name = match.Groups["field"].Value;
        for (var index = 0; index < columns.Count; index++)
        {
            if (!columns[index].Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            used[index] = true;
            return true;
        }

        return false;
    }
}
