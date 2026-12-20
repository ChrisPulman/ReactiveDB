// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Verifies typed parameters, common table expressions and session assignments in published applications.</summary>
internal static class SqlSessionChecks
{
    /// <summary>Runs a typed telemetry lookup with a quoted result name.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether execution preserves the expected value.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const int expected = 7;
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("SET VARIABLE latest = (SELECT 7 AS reading)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "PREPARE sample_read (INTEGER[]) AS WITH batch AS (SELECT $1[1] AS reading) SELECT reading AS \"sensor reading\" FROM batch",
            token).ConfigureAwait(false);
        var row = await database.Current.QuerySql("EXECUTE sample_read([getvariable('latest')])", token).SingleAsync().ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("DEALLOCATE sample_read", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("RESET VARIABLE latest", token).ConfigureAwait(false);
        return row["sensor reading"] is expected;
    }
}
