// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Exercises temporal telemetry reductions in the native consumer.</summary>
internal static class TemporalBatchChecks
{
    /// <summary>Checks typed results and a range crossing the Unix epoch.</summary>
    /// <returns>Verification completion.</returns>
    /// <exception cref="InvalidOperationException">Temporal values or the physical plan are incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const string sql = "SELECT MIN(d) AS day_key, MAX(ts) AS latest, COUNT(*) AS n FROM events "
            + "WHERE ts BETWEEN TIMESTAMP '1969-12-31 23:59:59.999999' AND TIMESTAMP '1970-01-01'";
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE events(d DATE, ts TIMESTAMP)", token).ConfigureAwait(false);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO events VALUES (DATE '1969-12-31', TIMESTAMP '1969-12-31 23:59:59.999999'), "
            + "(DATE '1970-01-01', TIMESTAMP '1970-01-01'), (NULL, TIMESTAMP 'infinity'), (NULL, NULL)",
            token).ConfigureAwait(false);
        var row = await db.Current.QuerySql(sql, token).SingleAsync().ConfigureAwait(false);
        const long expected = 2;
        if (!Equals(row["day_key"], DateOnly.FromDateTime(DateTime.UnixEpoch.AddDays(-1))) || !Equals(row["latest"], DateTime.UnixEpoch) || !Equals(row["n"], expected))
        {
            throw new InvalidOperationException("Temporal range produced incorrect values.");
        }

        var plan = await db.Current.QuerySql($"EXPLAIN {sql}", token).ToArrayAsync().ConfigureAwait(false);
        if (!Array.Exists(plan, static item => item["explain_key"] is "vectorized" && item["explain_value"] is "scan, filter, aggregate"))
        {
            throw new InvalidOperationException("Expected a temporal batch aggregate.");
        }
    }
}
