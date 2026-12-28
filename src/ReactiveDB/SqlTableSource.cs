// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Materializes a query once and derives a standalone schema for its scalar columns.</summary>
internal static class SqlTableSource
{
    /// <summary>Only simple identifiers can be used in persisted declarations.</summary>
    private static readonly Regex Identifier = new(@"\A\w+\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Plain or qualified column references.</summary>
    private static readonly Regex Reference = new("""\A(?:\w+|"[^"]*")(?:\.(?:\w+|"[^"]*"))*\z""", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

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

        var declared = DeclaredTypes(source.Names.Length, source.Origin);
        for (var index = 0; index < declared.Length; index++)
        {
            declared[index] = source.Origin?.Declaration(index) ?? declared[index];
        }

        var mapped = MappedColumns(source.Names, declared, source.Origin);
        var data = new List<object?[]>();
        await using var cursor = source.Rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var values = new object?[declared.Length];
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = Read(cursor.Current, source.Names[index], declared[index], mapped[index]);
            }

            data.Add(values);
        }

        var table = new SqlTable(Declaration(source.Names, declared, mapped));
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

    /// <summary>Reads a value of an output column.</summary>
    /// <param name="row">Query row.</param>
    /// <param name="name">Output label.</param>
    /// <param name="declared">Bound declaration, or null for a mapped column.</param>
    /// <param name="mapped">Observer of a mapped column.</param>
    /// <returns>Column value.</returns>
    /// <exception cref="FormatException">A JSON path from a column selected a list although the expression has a scalar type.</exception>
    private static object? Read(Row row, string name, string? declared, MappedColumn? mapped)
    {
        var value = row[name];
        mapped?.Observe(value);
        return declared is "JSON" or "VARCHAR" && value is object?[]
            ? throw new FormatException($"Column '{name}' has the type {declared} but a value is a list; use CAST to give its expression a type.")
            : value;
    }

    /// <summary>Finds columns that an application maps without an SQL type. Their values are the only source of a type.</summary>
    /// <param name="names">Output labels.</param>
    /// <param name="declared">Bound declarations.</param>
    /// <param name="source">Bound output metadata.</param>
    /// <returns>An observer for each mapped column, and null for the other columns.</returns>
    /// <exception cref="FormatException">An expression has no declared type.</exception>
    private static MappedColumn?[] MappedColumns(string[] names, string?[] declared, SqlOrigin? source)
    {
        var result = new MappedColumn?[names.Length];
        HashSet<string>? computed = null;
        for (var index = 0; index < names.Length; index++)
        {
            if (declared[index] is not null)
            {
                continue;
            }

            computed ??= Computed(source);
            result[index] = computed.Contains(names[index]) ? throw Untyped(names[index]) : new();
        }

        return result;
    }

    /// <summary>Finds the labels of projections that are more than a column reference.</summary>
    /// <param name="source">Bound output metadata.</param>
    /// <returns>Labels ignoring case.</returns>
    private static HashSet<string> Computed(SqlOrigin? source)
    {
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (source is null)
        {
            return labels;
        }

        foreach (var item in SqlGrammar.Split(SqlGrammar.Projection(source.Statement, out _)))
        {
            var alias = SqlGrammar.ColumnAlias.Match(item);
            if (alias.Success && !Reference.IsMatch(alias.Groups["input"].Value))
            {
                _ = labels.Add(alias.Groups["output"].Value);
            }
        }

        return labels;
    }

    /// <summary>Asks for a type that the statement does not give.</summary>
    /// <param name="name">Output label.</param>
    /// <returns>Creation error.</returns>
    private static FormatException Untyped(string name) => new($"Column '{name}' has no declared type; use CAST to give its expression a type.");

    /// <summary>Writes bound types as a persisted, independently bindable declaration.</summary>
    /// <param name="names">Output labels.</param>
    /// <param name="declared">Bound declarations, or null for mapped columns.</param>
    /// <param name="mapped">Observed values of mapped columns.</param>
    /// <returns>Schema text.</returns>
    /// <exception cref="FormatException">Unsupported type or label.</exception>
    private static string Declaration(string[] names, string?[] declared, MappedColumn?[] mapped)
    {
        var fields = new string[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            var name = names[index];
            if (!Identifier.IsMatch(name))
            {
                throw new FormatException("Use AS to give each expression a simple column name.");
            }

            fields[index] = $"{name} {declared[index] ?? mapped[index]!.Declaration() ?? throw Untyped(name)}";
        }

        return string.Join(", ", fields);
    }

    /// <summary>Types a mapped column from its values.</summary>
    private sealed class MappedColumn
    {
        /// <summary>Common type of the values.</summary>
        private SqlInferredType _type;

        /// <summary>Whether a value was found.</summary>
        private bool _found;

        /// <summary>Includes a value.</summary>
        /// <param name="value">Mapped value.</param>
        internal void Observe(object? value)
        {
            _found |= value is not null;
            _type.Observe(value, 0);
        }

        /// <summary>Describes the values.</summary>
        /// <returns>Declaration, or null without a value.</returns>
        internal string? Declaration() => _found ? _type.Declaration() : null;
    }
}
