// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises durable SQL tuple and union values in the published application.</summary>
internal static class TupleUnionChecks
{
    /// <summary>Creates and populates a table containing both composite types.</summary>
    /// <param name="file">The database file.</param>
    /// <returns>The verification task.</returns>
    internal static async Task WriteAsync(DatabaseFile file)
    {
        var token = CancellationToken.None;
        _ = await file.ExecuteSqlAsync("CREATE TABLE composite_smoke (id INTEGER PRIMARY KEY, pair TUPLE(INTEGER, VARCHAR), choice UNION(i INTEGER, s VARCHAR))", token).ConfigureAwait(false);
        _ = await file.ExecuteSqlAsync("INSERT INTO composite_smoke VALUES (1, ROW(7, 'tuple'), union_value(s := 'union'))", token).ConfigureAwait(false);
    }

    /// <summary>Checks the values after the database has been reopened.</summary>
    /// <param name="file">The recovered database file.</param>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">The recovered values differ from those inserted.</exception>
    internal static async Task VerifyAsync(DatabaseFile file)
    {
        const int expectedNumber = 7;
        const string sql = "SELECT pair[1] AS pair_number, pair[2] AS pair_text, union_tag(choice) AS choice_tag, "
            + "union_extract(choice, 's') AS choice_member FROM composite_smoke WHERE id = 1";
        var row = await file.Current.QuerySql(sql, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (row["pair_number"] is not expectedNumber || row["pair_text"] is not "tuple"
            || row["choice_tag"] is not "s" || row["choice_member"] is not "union")
        {
            throw new InvalidOperationException("SQL tuple or union values did not survive recovery.");
        }
    }
}
