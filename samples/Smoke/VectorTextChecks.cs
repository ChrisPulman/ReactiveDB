// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks mixed ordinal text predicates in the Native AOT package consumer.</summary>
internal static class VectorTextChecks
{
    /// <summary>Verifies lowered WHERE and aggregate FILTER predicates and their results.</summary>
    /// <returns>Completion of text selection verification.</returns>
    /// <exception cref="InvalidOperationException">The plan or aggregate results differ from the fixture.</exception>
    internal static async Task VerifyAsync()
    {
        const long expectedMatches = 2L;
        const decimal expectedTotal = 4M;
        const string sql = "SELECT COUNT(*) FILTER (WHERE CONTAINS(txt, needle)) AS matches, "
            + "SUM(amount) FILTER (WHERE LENGTH(txt) >= 3) AS total FROM text_input "
            + "WHERE STARTS_WITH(txt, 'a') OR ENDS_WITH(txt, 'z')";
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE text_input (txt VARCHAR, needle VARCHAR, amount INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO text_input VALUES ('alpha', 'ph', 1), ('az', 'z', 2), ('buzz', 'x', 3), ('beta', 'b', 4), (NULL, 'a', 5)",
            token).ConfigureAwait(false);
        var plan = await database.Current.QuerySql($"EXPLAIN {sql}", token)
            .FirstAsync(static row => row["explain_key"] is "vectorized", token).ConfigureAwait(false);
        var result = await database.Current.QuerySql(sql, token).SingleAsync(token).ConfigureAwait(false);
        if (plan["explain_value"] is not "scan, filter, aggregate filter, aggregate"
            || result["matches"] is not expectedMatches || result["total"] is not expectedTotal)
        {
            throw new InvalidOperationException("Native vector text selection smoke failed.");
        }
    }
}
