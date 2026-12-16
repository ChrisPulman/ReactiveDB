// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Materializes a query once and derives a standalone schema for its scalar columns.</summary>
internal static class SqlTableSource
{
    /// <summary>SQL type names for scalar query results.</summary>
    private static readonly FrozenDictionary<Type, string> Types = new Dictionary<Type, string>
    {
        [typeof(sbyte)] = "TINYINT",
        [typeof(byte)] = "UTINYINT",
        [typeof(short)] = "SMALLINT",
        [typeof(ushort)] = "USMALLINT",
        [typeof(int)] = "INTEGER",
        [typeof(uint)] = "UINTEGER",
        [typeof(long)] = "BIGINT",
        [typeof(ulong)] = "UBIGINT",
        [typeof(float)] = "REAL",
        [typeof(double)] = "DOUBLE",
        [typeof(bool)] = "BOOLEAN",
        [typeof(string)] = "VARCHAR",
        [typeof(Guid)] = "UUID",
        [typeof(DateOnly)] = "DATE",
        [typeof(TimeOnly)] = "TIME",
        [typeof(DateTime)] = "TIMESTAMP",
    }.ToFrozenDictionary();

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

        var types = new Type?[source.Names.Length];
        var scales = new int[types.Length];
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
                if (value is null)
                {
                    continue;
                }

                types[index] = CommonType(types[index], value.GetType());
                if (value is decimal number)
                {
                    scales[index] = Math.Max(scales[index], number.Scale);
                }
            }

            data.Add(values);
        }

        var table = new SqlTable(Declaration(source, types, scales));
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
    /// <returns>Declared types for direct references, including when the query has no rows.</returns>
    internal static string?[] DeclaredTypes(int width, SqlOrigin? source)
    {
        var result = new string?[width];
        if (source is not { } origin)
        {
            return result;
        }

        var (layout, statement) = origin;
        var mapping = new Dictionary<string, Func<SqlRecord, object?>>(layout.Selectors, StringComparer.OrdinalIgnoreCase);
        var expressions = SqlProjection.Bind(statement, SqlGrammar.Projection(statement, out _), layout.Selectors, mapping, null);
        for (var index = 0; index < Math.Min(expressions.Length, width); index++)
        {
            var alias = SqlGrammar.ColumnAlias.Match(expressions[index]);
            var input = alias.Success ? alias.Groups["input"].Value : expressions[index];
            if (!mapping.ContainsKey(input))
            {
                continue;
            }

            var name = input[(input.IndexOf('.') + 1)..];
            result[index] = layout.Columns[layout.Selectors.IndexOf(name)].TypeName;
        }

        return result;
    }

    /// <summary>Widens integral inputs and decimals without narrowing a later row.</summary>
    /// <param name="prior">Existing type or null.</param>
    /// <param name="next">New non-null type.</param>
    /// <returns>Common storage type.</returns>
    /// <exception cref="FormatException">No implicit common type.</exception>
    private static Type CommonType(Type? prior, Type next)
    {
        if (prior is null || prior == next)
        {
            return next;
        }

        if (Integral(prior) && Integral(next))
        {
            return typeof(long);
        }

        if ((prior == typeof(decimal) || Integral(prior)) && (next == typeof(decimal) || Integral(next)))
        {
            return typeof(decimal);
        }

        throw new FormatException("Use an explicit CAST to unify incompatible query types.");

        static bool Integral(Type type) => type == typeof(int) || type == typeof(long);
    }

    /// <summary>Converts inferred types into a persisted, independently bindable declaration.</summary>
    /// <param name="source">Bound query.</param>
    /// <param name="types">Inferred scalar types.</param>
    /// <param name="scales">Maximum decimal scales.</param>
    /// <returns>Schema text.</returns>
    /// <exception cref="FormatException">Unsupported type or label.</exception>
    private static string Declaration(SqlResult source, Type?[] types, int[] scales)
    {
        var names = source.Names;
        var declared = DeclaredTypes(source.Names.Length, source.Origin);
        var fields = new string[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            var name = names[index];
            if (!Identifier.IsMatch(name))
            {
                throw new FormatException("Use AS to give each expression a simple column name.");
            }

            if (declared[index] is { } original)
            {
                fields[index] = $"{name} {original}";
                continue;
            }

            var type = types[index] ?? typeof(int);
            if (type == typeof(decimal))
            {
                fields[index] = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name} DECIMAL(28,{scales[index]})");
                continue;
            }

            var sql = Types.TryGetValue(type, out var scalar) ? scalar : throw new FormatException("Unsupported stored result type.");
            fields[index] = $"{name} {sql}";
        }

        return string.Join(", ", fields);
    }
}
