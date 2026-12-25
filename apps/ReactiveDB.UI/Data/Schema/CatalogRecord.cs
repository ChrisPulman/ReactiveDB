// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Turns provider rows into the named rows that catalogs read.</summary>
internal static class CatalogRecord
{
    /// <summary>Creates the query function of a relational database.</summary>
    /// <param name="database">Database that opens a connection for each query.</param>
    /// <returns>The query function.</returns>
    internal static CatalogQuery From(RelationalDatabase database) =>
        (sql, parameters, cancellationToken) => database.QuerySqlAsync(sql, parameters, Read, cancellationToken);

    /// <summary>Copies one row. Servers differ in the case of column names.</summary>
    /// <param name="record">Current provider row.</param>
    /// <returns>Values by name without regard to case.</returns>
    internal static IReadOnlyDictionary<string, object?> Read(IDataRecord record)
    {
        var row = new Dictionary<string, object?>(record.FieldCount, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < record.FieldCount; index++)
        {
            row[record.GetName(index)] = record.IsDBNull(index) ? null : record.GetValue(index);
        }

        return row;
    }
}
