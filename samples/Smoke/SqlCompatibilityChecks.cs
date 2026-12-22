// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks ordered paging, alias binding, recursion and null-preserving unpivot under Native AOT.</summary>
internal static class SqlCompatibilityChecks
{
    /// <summary>Executes representative compatibility queries through the public package API.</summary>
    /// <returns>Completion of compatibility verification.</returns>
    /// <exception cref="InvalidOperationException">A query returns an unexpected result.</exception>
    internal static async Task VerifyAsync()
    {
        const int slicedId = 2;
        const int aliasFirst = 3;
        const int recursiveCount = 3;
        const int unpivotCount = 2;
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE compatibility_rows (id INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO compatibility_rows VALUES (1), (3), (2)", token).ConfigureAwait(false);
        var slice = await database.Current.QuerySql(
            "SELECT id FROM compatibility_rows ORDER BY id DESC LIMIT 1 OFFSET 1",
            token).SingleAsync().ConfigureAwait(false);
        var alias = await database.Current.QuerySql(
            "SELECT -id AS id, id AS original FROM compatibility_rows ORDER BY id LIMIT 1",
            token).SingleAsync().ConfigureAwait(false);
        var recursive = await database.Current.QuerySql(
            "WITH RECURSIVE sequence(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM sequence WHERE n < 3) SELECT n FROM sequence ORDER BY n",
            token).ToArrayAsync(token).ConfigureAwait(false);
        var unpivot = await database.Current.QuerySql(
            "SELECT * FROM (VALUES (1,NULL)) t(a,b) UNPIVOT INCLUDE NULLS (v FOR k IN (a,b))",
            token).ToArrayAsync(token).ConfigureAwait(false);
        if (slice["id"] is not slicedId || alias["original"] is not aliasFirst
            || recursive.Length != recursiveCount || !Equals(recursive[0]["n"], 1) || !Equals(recursive[^1]["n"], recursiveCount)
            || unpivot.Length != unpivotCount
            || !Array.Exists(unpivot, static row => row["k"] is "b" && row["v"] is null)
            || !Array.Exists(unpivot, static row => row["k"] is "a" && row["v"] is 1))
        {
            throw new InvalidOperationException("SQL compatibility smoke failed.");
        }
    }
}
