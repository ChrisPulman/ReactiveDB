// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks computed numeric projections in published applications.</summary>
internal static class VectorizedComputedChecks
{
    /// <summary>Verifies calibration results, null propagation, and vectorized plans.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether the plans and results match.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const int missingReadingId = 2;
        const int rowCount = 2;
        const double Expected = 5D;
        const string Query = "SELECT id, reading * 2.0 + adjustment AS calibrated FROM smoke_calibration";
        const string Filtered = $"{Query} WHERE id > 0";
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_calibration (id INTEGER, reading DOUBLE, adjustment INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO smoke_calibration VALUES (1, 2.0, 1), (2, NULL, 1), (0, 9.0, 1)", token).ConfigureAwait(false);

        var scanPlan = await database.Current.QuerySql($"EXPLAIN {Query}", token).FirstAsync(static row => row["explain_key"] is "vectorized").ConfigureAwait(false);
        var filterPlan = await database.Current.QuerySql($"EXPLAIN {Filtered}", token).FirstAsync(static row => row["explain_key"] is "vectorized").ConfigureAwait(false);
        var rows = await database.Current.QuerySql(Filtered, token).ToArrayAsync().ConfigureAwait(false);
        return scanPlan["explain_value"] is "scan, computed projection"
            && filterPlan["explain_value"] is "scan, filter, computed projection"
            && rows.Length == rowCount
            && Array.Exists(rows, static row => row["id"] is 1 && row["calibrated"] is Expected)
            && Array.Exists(rows, static row => row["id"] is missingReadingId && row["calibrated"] is null);
    }
}
