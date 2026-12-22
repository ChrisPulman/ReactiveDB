// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Preserves nullability of direct join projections without scanning rows.</summary>
internal static class SqlJoinNullability
{
    /// <summary>Attaches known nullability for direct references in a joined projection.</summary>
    /// <param name="result">Bound joined output.</param>
    /// <param name="statement">Parsed join.</param>
    /// <param name="schema">Join bindings.</param>
    /// <param name="left">Left input.</param>
    /// <param name="right">Right input.</param>
    /// <returns>The bound output with optional nullability annotations.</returns>
    internal static SqlResult Bind(SqlResult result, Match statement, SqlJoinSchema schema, SqlResult left, SqlResult right)
    {
        var kind = statement.Groups["kind"].Value.ToUpperInvariant();
        var leftValues = Source(left);
        var rightValues = Source(right);
        var values = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);
        Add(values, left.Names, leftValues, SqlProjection.Source(statement, false), kind is "RIGHT" or "FULL");
        Add(values, right.Names, rightValues, SqlProjection.Source(statement, true), kind is "LEFT" or "FULL");
        Shared(values, statement, left.Names, right.Names, leftValues, rightValues, kind);

        var selected = SqlGrammar.Projection(statement, out _);
        var expressions = selected == "*" ? schema.Visible : Expressions(statement, selected, schema.Columns, schema.Visible);
        var nullable = Project(expressions, result.Names.Length, schema, values);
        if (nullable is null)
        {
            return result;
        }

        var origin = result.Origin ?? new SqlOrigin(null, statement);
        return result with { Origin = origin with { Nullable = nullable } };
    }

    /// <summary>Reads nullability for direct source projections, leaving expressions unknown.</summary>
    /// <param name="source">Bound input.</param>
    /// <returns>Known nullability in output order.</returns>
    internal static bool?[] Source(SqlResult source)
    {
        if (source.Origin?.Nullable is { } known && known.Length == source.Names.Length)
        {
            return known;
        }

        var result = new bool?[source.Names.Length];
        if (source.Origin is not { Layout: { } layout, Statement: { } statement })
        {
            return result;
        }

        var selected = SqlGrammar.Projection(statement, out _);
        if (selected == "*")
        {
            return Direct(layout, result);
        }

        var expressions = Expressions(statement, selected, layout.Selectors, null);
        for (var index = 0; index < Math.Min(expressions.Length, result.Length); index++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(expressions[index]);
            var input = alias.Success ? alias.Groups["input"].Value : expressions[index];
            var name = input[(input.IndexOf('.') + 1)..];
            var columnIndex = layout.Selectors.IndexOf(name);
            if (columnIndex >= 0)
            {
                result[index] = !layout.Columns[columnIndex].Required && !layout.KeyColumns.Contains(name);
            }
        }

        return result;
    }

    /// <summary>Allocates projection annotations only when at least one reference has known nullability.</summary>
    /// <param name="expressions">Projection expressions.</param>
    /// <param name="width">Output width.</param>
    /// <param name="schema">Visible join bindings.</param>
    /// <param name="values">Source annotations by reference.</param>
    /// <returns>Known annotations or null when all outputs are unknown.</returns>
    private static bool?[]? Project(string[] expressions, int width, SqlJoinSchema schema, Dictionary<string, bool?> values)
    {
        bool?[]? nullable = null;
        for (var index = 0; index < Math.Min(expressions.Length, width); index++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(expressions[index]);
            var input = alias.Success ? alias.Groups["input"].Value : expressions[index];
            if (!schema.Columns.ContainsKey(input) || !values.TryGetValue(input, out var value) || !value.HasValue)
            {
                continue;
            }

            nullable ??= new bool?[width];
            nullable[index] = value;
        }

        return nullable;
    }

    /// <summary>Resolves coalesced USING and NATURAL key nullability.</summary>
    /// <param name="values">Join bindings.</param>
    /// <param name="statement">Parsed join.</param>
    /// <param name="leftNames">Left source labels.</param>
    /// <param name="rightNames">Right source labels.</param>
    /// <param name="leftValues">Left source nullability.</param>
    /// <param name="rightValues">Right source nullability.</param>
    /// <param name="kind">Join direction.</param>
    private static void Shared(Dictionary<string, bool?> values, Match statement, string[] leftNames, string[] rightNames, bool?[] leftValues, bool?[] rightValues, string kind)
    {
        foreach (var key in SqlJoinSchema.Shared(statement, leftNames, rightNames))
        {
            var leftIndex = Array.FindIndex(leftNames, name => name.Equals(key, StringComparison.OrdinalIgnoreCase));
            var rightIndex = Array.FindIndex(rightNames, name => name.Equals(key, StringComparison.OrdinalIgnoreCase));
            values[key] = kind switch
            {
                "RIGHT" => rightValues[rightIndex],
                "FULL" => Merge(leftValues[leftIndex], rightValues[rightIndex]),
                _ => leftValues[leftIndex],
            };
        }
    }

    /// <summary>Extracts simple projection text and expands only projections that need it.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="statement">Parsed selection.</param>
    /// <param name="selected">Non-wildcard projection text.</param>
    /// <param name="columns">Input bindings.</param>
    /// <param name="visible">Joined wildcard names, if applicable.</param>
    /// <returns>Output expressions in projection order.</returns>
    private static string[] Expressions<T>(Match statement, string selected, IReadOnlyDictionary<string, Func<T, object?>> columns, string[]? visible)
    {
        if (!selected.Contains('*') && !SqlColumns.Required(selected))
        {
            return SqlGrammar.Split(selected);
        }

        var mapping = new Dictionary<string, Func<T, object?>>(columns, StringComparer.OrdinalIgnoreCase);
        return SqlProjection.Bind(statement, selected, columns, mapping, visible);
    }

    /// <summary>Reads exact wildcard nullability directly from the source declaration.</summary>
    /// <param name="layout">Source declaration.</param>
    /// <param name="result">Output annotations.</param>
    /// <returns>The populated annotations.</returns>
    private static bool?[] Direct(SqlLayout layout, bool?[] result)
    {
        for (var index = 0; index < Math.Min(layout.Columns.Length, result.Length); index++)
        {
            var column = layout.Columns[index];
            result[index] = !column.Required && !layout.KeyColumns.Contains(column.Name);
        }

        return result;
    }

    /// <summary>Adds qualified and unambiguous source nullability.</summary>
    /// <param name="values">Bindings being populated.</param>
    /// <param name="names">Source output names.</param>
    /// <param name="nullable">Source nullability.</param>
    /// <param name="alias">Source qualifier.</param>
    /// <param name="extended">Whether the join can null-extend this side.</param>
    private static void Add(Dictionary<string, bool?> values, string[] names, bool?[] nullable, string alias, bool extended)
    {
        for (var index = 0; index < names.Length; index++)
        {
            var value = extended ? true : nullable[index];
            values[$"{alias}.{names[index]}"] = value;
            values[names[index]] = value;
        }
    }

    /// <summary>Combines source nullability for a full-join coalesced key.</summary>
    /// <param name="left">Left key nullability.</param>
    /// <param name="right">Right key nullability.</param>
    /// <returns>Whether either source may contribute a null key, or unknown.</returns>
    private static bool? Merge(bool? left, bool? right) => left | right;
}
