// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Native view metadata over a captured catalog.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Fields exposed by the native view catalog.</summary>
    private static readonly SqlMetadata ViewsMetadata = new(
        "database_name database_oid schema_name schema_oid view_name view_oid comment tags internal temporary column_count sql");

    /// <summary>Enumerates view definitions without executing them.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>One row per captured view.</returns>
    private IEnumerable<object?[]> ViewsRows(CancellationToken token)
    {
        foreach (var (name, entry, id) in Relations(token))
        {
            token.ThrowIfCancellationRequested();
            if (entry is not SqlView view)
            {
                continue;
            }

            var count = 0;
            foreach (var column in entry.ColumnNames)
            {
                token.ThrowIfCancellationRequested();
                count++;
            }

            var (schema, relation) = SqlSchemaNames.Present(name);
            yield return [Catalog, 0, schema, SchemaId(schema), relation, id, null, null, false, SqlSchemaNames.IsTemporary(name), count, SqlQuotedNames.Restore(view.Definition, true)];
        }
    }
}
