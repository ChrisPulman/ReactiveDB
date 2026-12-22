// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks nullable boolean SQL grouping and typed filtered projections under Native AOT.</summary>
internal static class BooleanChecks
{
    /// <summary>Checks true, false and null groups alongside WHERE TRUE projection values.</summary>
    /// <returns>Completion of boolean SQL verification.</returns>
    /// <exception cref="InvalidOperationException">Boolean groups or projected CLR types are incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const int expectedGroups = 3;
        const int expectedRows = 4;
        const long trueCount = 2L;
        const long singleCount = 1L;
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE boolean_input (id INTEGER, flag BOOLEAN, label VARCHAR)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO boolean_input VALUES (1, TRUE, 'a'), (2, FALSE, 'b'), (3, NULL, 'c'), (4, TRUE, 'd')", token).ConfigureAwait(false);
        var groups = await database.Current.QuerySql(
            "SELECT flag, COUNT(*) AS n FROM boolean_input GROUP BY flag",
            token).ToArrayAsync(token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(
            "SELECT id, flag, label FROM boolean_input WHERE TRUE ORDER BY id",
            token).ToArrayAsync(token).ConfigureAwait(false);
        if (groups.Length != expectedGroups || rows.Length != expectedRows
            || !Array.Exists(groups, static row => row["flag"] is true && row["n"] is trueCount)
            || !Array.Exists(groups, static row => row["flag"] is false && row["n"] is singleCount)
            || !Array.Exists(groups, static row => row["flag"] is null && row["n"] is singleCount)
            || !ValidProjection(rows))
        {
            throw new InvalidOperationException("Native boolean SQL smoke failed.");
        }
    }

    /// <summary>Checks projected values retain integer, boolean and text CLR types.</summary>
    /// <param name="rows">Rows ordered by their integral identifier.</param>
    /// <returns>Whether projected values and nulls match the fixture.</returns>
    private static bool ValidProjection(IReadOnlyDictionary<string, object?>[] rows) =>
        rows[0]["id"] is 1 && rows[0]["flag"] is true && rows[0]["label"] is "a"
        && rows[1]["flag"] is false && rows[2]["flag"] is null;
}
