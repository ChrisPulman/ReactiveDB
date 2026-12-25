// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Reads the types that users of PostgreSQL defined, because tables cannot be created without them.</summary>
internal static class TypeDefinitions
{
    /// <summary>End of the type of a list.</summary>
    private const string ListMark = "[]";

    /// <summary>Lists the types with their definition, which is missing for types with several fields and for ranges.</summary>
    private const string Query = """
        SELECT pg_catalog.format_type(t.oid, NULL), n.nspname, t.typname, t.typtype::text,
          CASE t.typtype
            WHEN 'e' THEN (SELECT string_agg(pg_catalog.quote_literal(e.enumlabel), ', ' ORDER BY e.enumsortorder) FROM pg_catalog.pg_enum e WHERE e.enumtypid = t.oid)
            WHEN 'd' THEN pg_catalog.format_type(t.typbasetype, t.typtypmod) || CASE WHEN t.typnotnull THEN ' NOT NULL' ELSE '' END || COALESCE(' DEFAULT ' || t.typdefault, '')
              || COALESCE((SELECT string_agg(' CONSTRAINT ' || pg_catalog.quote_ident(c.conname) || ' ' || pg_catalog.pg_get_constraintdef(c.oid), '' ORDER BY c.conname)
                FROM pg_catalog.pg_constraint c WHERE c.contypid = t.oid AND c.contype = 'c'), '')
          END
        FROM pg_catalog.pg_type t
          JOIN pg_catalog.pg_namespace n ON n.oid = t.typnamespace
          LEFT JOIN pg_catalog.pg_class r ON r.oid = t.typrelid
        WHERE n.nspname NOT IN ('pg_catalog', 'information_schema') AND (t.typtype IN ('e', 'd', 'r') OR r.relkind = 'c')
        ORDER BY t.typtype DESC, 1
        """;

    /// <summary>Reads the types that columns use.</summary>
    /// <param name="session">Source.</param>
    /// <param name="tables">Tables.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Type names with the statement that creates a missing type, or null when the statement is unknown, and the allowed values of a list.</returns>
    internal static async Task<IReadOnlyList<(string Name, string? Sql, IReadOnlyList<string>? Values)>> ReadAsync(
        IDataSession session,
        IReadOnlyList<TableModel> tables,
        CancellationToken cancellationToken)
    {
        var types = new List<(string Name, string? Sql, IReadOnlyList<string>? Values)>();
        if (session.Dialect != SqlDialects.PostgreSql)
        {
            return types;
        }

        var used = new HashSet<string>();
        foreach (var table in tables)
        {
            foreach (var column in table.Columns)
            {
                _ = used.Add(column.Type.Replace(ListMark, string.Empty, StringComparison.Ordinal));
            }
        }

        var result = await session.ExecuteAsync(Query, cancellationToken).ConfigureAwait(false);
        await foreach (var row in result.Rows!.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (row is not [string type, string schema, string name, string kind, var definition] || !used.Contains(type))
            {
                continue;
            }

            var isList = kind is "e";
            types.Add(definition is string text
                ? (type, Create(session.Dialect.Relation(new(CatalogKind.Table, name, schema)), isList, text), isList ? SampleLimits.Constants(text, 0) : null)
                : (type, null, null));
        }

        return types;
    }

    /// <summary>Writes the statement that creates a type. PostgreSQL has no other way to skip an existing one.</summary>
    /// <param name="name">Quoted name.</param>
    /// <param name="isList">Whether the type is a list of allowed values.</param>
    /// <param name="definition">Allowed values, or the type and its conditions.</param>
    /// <returns>The statement.</returns>
    private static string Create(string name, bool isList, string definition)
    {
        var create = isList ? $"CREATE TYPE {name} AS ENUM ({definition})" : $"CREATE DOMAIN {name} AS {definition}";
        return $"DO {SqlName.Literal($"BEGIN {create}; EXCEPTION WHEN duplicate_object THEN NULL; END")}";
    }
}
