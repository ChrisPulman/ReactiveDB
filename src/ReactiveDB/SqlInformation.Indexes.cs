// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Exposes captured SQL index definitions.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Index catalog columns.</summary>
    private static readonly SqlMetadata IndexesMetadata = new(
        "database_name database_oid schema_name schema_oid table_name table_oid index_name index_oid is_unique is_primary expressions sql");

    /// <summary>Enumerates primary, unique and secondary SQL indexes.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Captured index records.</returns>
    private IEnumerable<object?[]> IndexesRows(CancellationToken token)
    {
        var identity = 0;
        foreach (var relation in Relations(token))
        {
            token.ThrowIfCancellationRequested();
            if (relation.Entry is not SqlTable table)
            {
                continue;
            }

            if (table.Layout.Positions.Length > 0)
            {
                yield return IndexRecord(relation.Name, relation.Id, Array.ConvertAll(table.Layout.Positions, position => table.Layout.Columns[position].Name), null, identity, (true, true, null));
                identity++;
            }

            foreach (var index in table.Indexes)
            {
                token.ThrowIfCancellationRequested();
                yield return IndexRecord(relation.Name, relation.Id, index.Fields(table.Layout.Columns), index.Name, identity, (true, false, index.Guard));
                identity++;
            }

            foreach (var index in table.Lookups)
            {
                token.ThrowIfCancellationRequested();
                yield return IndexRecord(relation.Name, relation.Id, index.Projection.Fields(table.Layout.Columns), index.Projection.Name, identity, (false, false, index.Projection.Guard));
                identity++;
            }

            foreach (var index in table.Methods)
            {
                token.ThrowIfCancellationRequested();
                var definition = index.Definition;
                var record = IndexRecord(relation.Name, relation.Id, [definition.Expression], definition.Name, identity, (false, false, null));
                record[^1] = definition.Statement(SqlQuotedNames.Restore(definition.Name, true), SqlQuotedNames.Restore(relation.Name, true), SqlQuotedNames.Restore(definition.Expression));
                yield return record;
                identity++;
            }
        }
    }

    /// <summary>Projects an index using storage column order.</summary>
    /// <param name="name">Qualified table name.</param>
    /// <param name="tableId">Relation identifier.</param>
    /// <param name="expressions">Canonical indexed fields in key order.</param>
    /// <param name="indexName">Declared index name.</param>
    /// <param name="identity">Index identifier.</param>
    /// <param name="flags">Uniqueness, primary key status and optional predicate.</param>
    /// <returns>Catalog record.</returns>
    private object?[] IndexRecord(string name, long tableId, string[] expressions, string? indexName, int identity, (bool Unique, bool Primary, SqlIndexGuard? Guard) flags)
    {
        var (schema, relation) = SqlSchemaNames.Present(name);
        var expression = SqlQuotedNames.Restore(string.Join(", ", expressions));
        var target = $"{SqlQuotedNames.Restore(name, true)} ({expression}){SqlQuotedNames.Restore(flags.Guard?.Clause ?? string.Empty)}";
        var sql = indexName is null
            ? null
            : $"CREATE {(flags.Unique ? "UNIQUE " : string.Empty)}INDEX {SqlQuotedNames.Restore(indexName, true)} ON {target}";
        return [Catalog, 0, schema, SchemaId(schema), relation, tableId, indexName is null ? null : SqlQuotedNames.Decode(indexName), identity, flags.Unique, flags.Primary, expression, sql];
    }
}
