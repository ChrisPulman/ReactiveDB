// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Validates batch selection over nullable telemetry in the installed package.</summary>
internal static class PatternChecks
{
    /// <summary>Combines Unicode pattern matching and null-safe comparisons.</summary>
    /// <returns>Completion after checking the matching row and aggregate.</returns>
    /// <exception cref="InvalidOperationException">The installed reader returned the wrong selection.</exception>
    internal static async Task VerifyAsync()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE sensors (id INTEGER, site VARCHAR, status INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO sensors VALUES (1, 'Étage_A', NULL), (2, 'étage_B', 0), (3, NULL, 1)", token).ConfigureAwait(false);
        const string select = "SELECT id FROM sensors WHERE site ILIKE 'étage!_%' ESCAPE '!' AND status IS DISTINCT FROM 0";
        var row = await database.Current.QuerySql(select, token).SingleAsync(token).ConfigureAwait(false);
        const string aggregate = "SELECT COUNT(*) AS n FROM sensors WHERE site SIMILAR TO '(É|é)tage_[AB]'";
        var count = await database.Current.QuerySql(aggregate, token).SingleAsync(token).ConfigureAwait(false);
        const long expected = 2;
        if (row["id"] is not 1 || count["n"] is not expected)
        {
            throw new InvalidOperationException("Unexpected telemetry selection.");
        }
    }
}
