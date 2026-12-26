// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Walks join declarations without constructing or reading source rows.</summary>
internal static class SqlViewJoinTypes
{
    /// <summary>Projects the final join scope using only catalog declarations.</summary>
    /// <param name="definition">Stored query.</param>
    /// <param name="first">First join.</param>
    /// <param name="joins">Offsets for a join chain.</param>
    /// <param name="width">Public view width.</param>
    /// <param name="resolve">Metadata-only source lookup.</param>
    /// <returns>Declarations, or null for a source without catalog metadata.</returns>
    internal static string?[]? Project(string definition, Match first, List<int>? joins, int width, Func<string, (string[] Names, string?[] Types)?> resolve)
    {
        if (resolve(first.Groups["table"].Value) is not { } left)
        {
            return null;
        }

        SqlJoinSchema? previous = null;
        var index = 0;
        while (true)
        {
            var last = joins is null || index == joins.Count - 1;
            var end = last ? definition.Length : joins![index + 1];
            var statement = index == 0 ? first : SqlGrammar.Parse(string.Concat(definition.AsSpan(0, joins![0]), definition.AsSpan(joins[index], end - joins[index])));
            if (statement.Groups["rightArgs"].Success || resolve(statement.Groups["right"].Value) is not { } right)
            {
                return null;
            }

            var shared = SqlJoinSchema.Shared(statement, left.Names, right.Names);
            var schema = new SqlJoinSchema(statement, left.Names, right.Names, shared, previous, null);
            schema.Declare(left.Names, left.Types, right.Names, right.Types, shared, previous);
            if (last)
            {
                return ProjectSchema(statement, schema, width);
            }

            left = (Array.ConvertAll(schema.Visible, static name => name[(name.IndexOf('.') + 1)..]), left.Types);
            previous = schema;
            index++;
        }
    }

    /// <summary>Projects declarations from the final joined schema.</summary>
    /// <param name="statement">Parsed final join.</param>
    /// <param name="schema">Final joined schema.</param>
    /// <param name="width">Public view width.</param>
    /// <returns>Projected declarations.</returns>
    private static string?[] ProjectSchema(Match statement, SqlJoinSchema schema, int width)
    {
        var mapping = new Dictionary<string, Func<SqlJoinPair, object?>>(schema.Columns, StringComparer.OrdinalIgnoreCase);
        var expressions = SqlProjection.Bind(statement, SqlGrammar.Projection(statement, out _), schema.Columns, mapping, schema.Visible);
        var result = new string?[width];
        for (var position = 0; position < Math.Min(width, expressions.Length); position++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(expressions[position]);
            var input = alias.Success ? alias.Groups["input"].Value : expressions[position];
            result[position] = mapping.TryGetValue(input, out var reader) ? SqlTypeInspection.Declaration(reader) : SqlViewTypes.Expression(input, mapping);
        }

        return result;
    }
}
