// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks mixed hidden distinct keys in the published application.</summary>
internal static class DistinctScanChecks
{
    /// <summary>Verifies filtering and pagination around a mixed text and double DISTINCT ON scan.</summary>
    /// <returns>Completion of distinct scan verification.</returns>
    /// <exception cref="InvalidOperationException">The lowered plan or result differs from the fixture.</exception>
    internal static async Task VerifyAsync()
    {
        const int expectedColumns = 1;
        const int expectedWinner = 20;
        const string sql = "SELECT DISTINCT ON (label, reading) payload AS winner FROM distinct_scan "
            + "WHERE active = 1 LIMIT 1 OFFSET 1";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE distinct_scan (label VARCHAR, reading DOUBLE, payload INTEGER, active INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO distinct_scan VALUES ('a', 2.5, 99, 0), ('a', 1.5, 10, 1), ('a', 1.5, 11, 1), "
            + "('a', 2.5, 20, 1), ('a', 2.5, 21, 1), ('b', 2.5, 30, 1)", token).ConfigureAwait(false);
        var plan = await database.Current.QuerySql($"EXPLAIN {sql}", token)
            .FirstAsync(static row => row["explain_key"] is "vectorized", token).ConfigureAwait(false);
        var result = await database.Current.QuerySql(sql, token).SingleAsync(token).ConfigureAwait(false);
        if (plan["explain_value"] is not "scan, filter, distinct, projection"
            || result.Count != expectedColumns || result["winner"] is not expectedWinner)
        {
            throw new InvalidOperationException("Mixed-key distinct scan smoke failed.");
        }

        const string percentage = "SELECT DISTINCT label FROM distinct_scan LIMIT 99.999999999999999999999999999999999999%";
        var first = await database.Current.QuerySql(percentage, token).SingleAsync(token).ConfigureAwait(false);
        if (first["label"] is not "a")
        {
            throw new InvalidOperationException("Distinct percentage smoke failed.");
        }

        await VerifyCalculatedAsync(database, token).ConfigureAwait(false);
    }

    /// <summary>Checks a hidden calculated key and an independently computed output.</summary>
    /// <param name="database">Populated sample database.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Completion of the arithmetic scan check.</returns>
    /// <exception cref="InvalidOperationException">The expected calculated winner was unavailable.</exception>
    private static async Task VerifyCalculatedAsync(Database database, CancellationToken token)
    {
        const int winner = 21;
        const string sql = "SELECT DISTINCT ON (reading * 2) payload + 1 AS v FROM distinct_scan WHERE active = 1 OFFSET 1";
        var result = await database.Current.QuerySql(sql, token).SingleAsync(token).ConfigureAwait(false);
        if (result["v"] is not winner)
        {
            throw new InvalidOperationException("Calculated distinct scan smoke failed.");
        }

        const int runnerUp = 20;
        const string page = "SELECT DISTINCT ON (label, reading) payload FROM distinct_scan WHERE active = 1 ORDER BY payload ASC LIMIT 1 OFFSET 1";
        var second = await database.Current.QuerySql(page, token).SingleAsync(token).ConfigureAwait(false);
        if (second["payload"] is not runnerUp)
        {
            throw new InvalidOperationException("Ordered distinct page smoke failed.");
        }
    }
}
