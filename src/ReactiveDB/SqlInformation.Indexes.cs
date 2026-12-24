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
                yield return IndexRecord(relation.Name, relation.Id, table, table.Layout.Positions, null, identity, (true, true, null));
                identity++;
            }

            foreach (var index in table.Indexes)
            {
                token.ThrowIfCancellationRequested();
                yield return IndexRecord(relation.Name, relation.Id, table, index.Positions, index.Name, identity, (true, false, index.Guard));
                identity++;
            }

            foreach (var index in table.Lookups)
            {
                token.ThrowIfCancellationRequested();
                yield return IndexRecord(relation.Name, relation.Id, table, index.Projection.Positions, index.Projection.Name, identity, (false, false, index.Projection.Guard));
                identity++;
            }
        }
    }

    /// <summary>Projects an index using storage column order.</summary>
    /// <param name="name">Qualified table name.</param>
    /// <param name="tableId">Relation identifier.</param>
    /// <param name="table">Captured table.</param>
    /// <param name="positions">Indexed storage offsets.</param>
    /// <param name="indexName">Declared index name.</param>
    /// <param name="identity">Index identifier.</param>
    /// <param name="flags">Uniqueness, primary key status and optional predicate.</param>
    /// <returns>Catalog record.</returns>
    private object?[] IndexRecord(string name, int tableId, SqlTable table, int[] positions, string? indexName, int identity, (bool Unique, bool Primary, SqlIndexGuard? Guard) flags)
    {
        var expressions = new string[positions.Length];
        for (var index = 0; index < positions.Length; index++)
        {
            expressions[index] = table.Layout.Columns[positions[index]].Name;
        }

        var (schema, relation) = SqlSchemaNames.Split(name);
        var expression = string.Join(", ", expressions);
        var sql = indexName is null
            ? null
            : $"CREATE {(flags.Unique ? "UNIQUE " : string.Empty)}INDEX {SqlSchemaNames.Display(indexName)} ON {SqlSchemaNames.Display(name)} ({expression}){flags.Guard?.Clause}";
        return [Catalog, 0, schema, SchemaId(schema), relation, tableId, indexName, identity, flags.Unique, flags.Primary, expression, sql];
    }
}
