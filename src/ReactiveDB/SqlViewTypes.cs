// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Projects view type metadata without evaluating row accessors.</summary>
internal static class SqlViewTypes
{
    /// <summary>Obtains standalone SELECT declarations without enumerating the constant row.</summary>
    /// <param name="definition">Original query text.</param>
    /// <param name="width">Stored view width.</param>
    /// <returns>Known result types or null for queries requiring a catalog.</returns>
    internal static string?[]? Standalone(string definition, int width)
    {
        const string select = "SELECT";
        var text = definition.AsSpan().Trim();
        if (!text.StartsWith(select, StringComparison.OrdinalIgnoreCase) || SqlCompound.Locate(definition).Start >= 0)
        {
            return null;
        }

        try
        {
            var statement = SqlConstants.Standalone(text[select.Length..].TrimStart().TrimEnd(';'));
            return Project(width, statement, [], []);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Maps direct references through view aliases and wildcard projections.</summary>
    /// <param name="width">Output width.</param>
    /// <param name="statement">Consumer projection.</param>
    /// <param name="names">Underlying public column names.</param>
    /// <param name="types">Underlying declared types.</param>
    /// <returns>Output declarations with unknown computed fields left null.</returns>
    internal static string?[] Project(int width, Match statement, IEnumerable<string> names, string?[] types)
    {
        var columns = new Dictionary<string, Func<string?[], object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            var position = columns.Count;
            columns.Add(name, values => values[position]);
        }

        var mapping = new Dictionary<string, Func<string?[], object?>>(columns, StringComparer.OrdinalIgnoreCase);
        var expressions = SqlProjection.Bind(statement, SqlGrammar.Projection(statement, out _), columns, mapping, null);
        var result = new string?[width];
        for (var index = 0; index < Math.Min(width, expressions.Length); index++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(expressions[index]);
            var input = alias.Success ? alias.Groups["input"].Value : expressions[index];
            result[index] = mapping.TryGetValue(input, out var read) ? (string?)read(types) : Expression(input, mapping);
        }

        return result;
    }

    /// <summary>Inspects a bound reader without invoking it or resolving external functions.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="input">Unaliased projection expression.</param>
    /// <param name="mapping">Visible fields.</param>
    /// <returns>Resolved expression type when statically known.</returns>
    internal static string? Expression<T>(string input, Dictionary<string, Func<T, object?>> mapping)
    {
        try
        {
            var reader = new SqlExpression<T>(input, mapping).Bind();
            return SqlCastReader<T>.TypeOf(reader.Target) is { } type ? SqlOrigin.Resolve(type) : null;
        }
        catch (Exception error) when (error is FormatException or ArgumentException)
        {
            return null;
        }
    }
}
