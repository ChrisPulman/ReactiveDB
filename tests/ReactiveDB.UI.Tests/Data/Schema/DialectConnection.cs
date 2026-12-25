// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Runs scripts and queries through the same access as the application.</summary>
internal static class DialectConnection
{
    /// <summary>Runs a query.</summary>
    /// <param name="database">Database.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Its rows.</returns>
    internal static async Task<List<object?[]>> QueryAsync(RelationalDatabase database, string sql)
    {
        var rows = new List<object?[]>();
        await foreach (var row in database.QuerySqlAsync(sql, null, Read, CancellationToken.None))
        {
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Runs a script.</summary>
    /// <param name="database">Database.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Completion.</returns>
    internal static async Task RunAsync(RelationalDatabase database, string sql) => _ = await database.ExecuteSqlAsync(sql, null, CancellationToken.None);

    /// <summary>Reads the values of one row.</summary>
    /// <param name="record">Row.</param>
    /// <returns>The values.</returns>
    private static object?[] Read(IDataRecord record)
    {
        var row = new object?[record.FieldCount];
        for (var index = 0; index < row.Length; index++)
        {
            row[index] = record.IsDBNull(index) ? null : record.GetValue(index);
        }

        return row;
    }
}
