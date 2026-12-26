// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Materializes a query once and derives a standalone schema for its scalar columns.</summary>
internal static class SqlTableSource
{
    /// <summary>Only simple identifiers can be used in persisted declarations.</summary>
    private static readonly Regex Identifier = new(@"\A\w+\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    /// <summary>Copies finite input into an isolated table without inheriting source constraints.</summary>
    /// <param name="source">Bound query.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>The fully populated table.</returns>
    internal static async ValueTask<SqlTable> CopyAsync(SqlResult source, CancellationToken token)
    {
        if (source.Rows is SqlDeferred pending)
        {
            source = await pending.ResolveAsync(token).ConfigureAwait(false);
        }

        var types = new SqlInferredType[source.Names.Length];
        var declared = DeclaredTypes(types.Length, source.Origin);
        var varying = new bool[types.Length];
        for (var index = 0; index < types.Length; index++)
        {
            declared[index] = source.Origin?.Declaration(index) ?? declared[index];
            varying[index] = declared[index]?.Contains(SqlVariantTypes.Declaration, StringComparison.Ordinal) == true;
        }

        var data = new List<object?[]>();
        await using var cursor = source.Rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var values = new object?[types.Length];
            for (var index = 0; index < values.Length; index++)
            {
                var value = cursor.Current[source.Names[index]];
                values[index] = value;
                if (!varying[index])
                {
                    types[index].Observe(value, 0);
                }
            }

            data.Add(values);
        }

        var table = new SqlTable(Declaration(source.Names, declared, types));
        var rows = new List<SqlRecord>(data.Count);
        foreach (var values in data)
        {
            token.ThrowIfCancellationRequested();
            rows.Add(table.Layout.Build(values, null));
        }

        _ = await table.Data.InsertAsync(rows, token).ConfigureAwait(false);
        return table;
    }

    /// <summary>Resolves simple named columns before falling back to value inference.</summary>
    /// <param name="width">Visible column count.</param>
    /// <param name="source">Optional original table projection.</param>
    /// <param name="describeView">Whether to bind computed fields for catalog inspection.</param>
    /// <returns>Declared types for direct references, including when the query has no rows.</returns>
    internal static string?[] DeclaredTypes(int width, SqlOrigin? source, bool describeView = false)
    {
        var result = new string?[width];
        if (source is not { Layout: { } layout, Statement: { } statement })
        {
            return result;
        }

        var selected = SqlGrammar.Projection(statement, out _);
        if (selected == "*")
        {
            for (var index = 0; index < Math.Min(layout.Columns.Length, width); index++)
            {
                result[index] = layout.Columns[index].TypeName;
            }

            return result;
        }

        var mapping = new Dictionary<string, Func<SqlRecord, object?>>(layout.Selectors, StringComparer.OrdinalIgnoreCase);
        var expressions = SqlProjection.Bind(statement, selected, layout.Selectors, mapping, null);
        for (var index = 0; index < Math.Min(expressions.Length, width); index++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(expressions[index]);
            var input = alias.Success ? alias.Groups["input"].Value : expressions[index];
            if (!mapping.ContainsKey(input))
            {
                if (describeView)
                {
                    result[index] = SqlViewTypes.Expression(input, mapping);
                }

                continue;
            }

            var name = input[(input.IndexOf('.') + 1)..];
            result[index] = layout.Columns[layout.Selectors.IndexOf(name)].TypeName;
        }

        return result;
    }

    /// <summary>Combines direct field declarations with explicit expression types.</summary>
    /// <param name="width">Output column count.</param>
    /// <param name="source">Bound output metadata.</param>
    /// <returns>Declarations in output order.</returns>
    internal static string?[] OutputTypes(int width, SqlOrigin? source)
    {
        var types = DeclaredTypes(width, source);
        if (source?.CastTypes is { } casts)
        {
            for (var index = 0; index < types.Length; index++)
            {
                types[index] = casts[index] ?? types[index];
            }
        }

        return types;
    }

    /// <summary>Converts inferred types into a persisted, independently bindable declaration.</summary>
    /// <param name="names">Output labels.</param>
    /// <param name="declared">Bound declarations, or null for inferred columns.</param>
    /// <param name="types">Inferred element types, dimensions and scales.</param>
    /// <returns>Schema text.</returns>
    /// <exception cref="FormatException">Unsupported type or label.</exception>
    private static string Declaration(string[] names, string?[] declared, SqlInferredType[] types)
    {
        var fields = new string[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            var name = names[index];
            if (!Identifier.IsMatch(name))
            {
                throw new FormatException("Use AS to give each expression a simple column name.");
            }

            fields[index] = $"{name} {declared[index] ?? types[index].Declaration()}";
        }

        return string.Join(", ", fields);
    }
}
