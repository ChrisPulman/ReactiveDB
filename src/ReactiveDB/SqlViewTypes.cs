// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Projects view type metadata without evaluating row accessors.</summary>
internal static class SqlViewTypes
{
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
            if (mapping.TryGetValue(input, out var read))
            {
                result[index] = (string?)read(types);
            }
        }

        return result;
    }
}
