// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks computed numeric projections in published applications.</summary>
internal static class VectorizedComputedChecks
{
    /// <summary>Plan field name.</summary>
    private const string Key = "explain_key";

    /// <summary>Plan field content.</summary>
    private const string Value = "explain_value";

    /// <summary>Vector operator label.</summary>
    private const string Operator = "vectorized";

    /// <summary>Computed output name.</summary>
    private const string Calibration = "calibrated";

    /// <summary>Verifies calibration results, null propagation, and vectorized plans.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether the plans and results match.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const int missingReadingId = 2;
        const int rowCount = 2;
        const double Expected = 5D;
        const decimal expectedExact = 1.75M;
        const string Query = "SELECT id, reading * 2.0 + adjustment AS calibrated, (id + 0.25) * 1.40 AS exact_value FROM smoke_calibration";
        const string Filtered = $"{Query} WHERE id > 0";
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_calibration (id INTEGER, reading DOUBLE, adjustment INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO smoke_calibration VALUES (1, 2.0, 1), (2, NULL, 1), (0, 9.0, 1)", token).ConfigureAwait(false);

        var scanPlan = await database.Current.QuerySql($"EXPLAIN {Query}", token).FirstAsync(static row => row[Key] is Operator, token).ConfigureAwait(false);
        var filterPlan = await database.Current.QuerySql($"EXPLAIN {Filtered}", token).FirstAsync(static row => row[Key] is Operator, token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(Filtered, token).ToArrayAsync(token).ConfigureAwait(false);
        return scanPlan[Value] is "scan, computed projection"
            && filterPlan[Value] is "scan, filter, computed projection"
            && rows.Length == rowCount
            && Array.Exists(rows, static row => row["id"] is 1 && row[Calibration] is Expected && row["exact_value"] is expectedExact)
            && Array.Exists(rows, static row => row["id"] is missingReadingId && row[Calibration] is null)
            && await VerifyOrderedAsync(database, token).ConfigureAwait(false);
    }

    /// <summary>Checks filtered top-N ordering by an aliased computed double and a direct secondary key.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="token">Cancellation token for SQL operations.</param>
    /// <returns>Whether the vectorized plan and projected rows match.</returns>
    private static async Task<bool> VerifyOrderedAsync(Database database, CancellationToken token)
    {
        const int expectedRows = 3;
        const int secondId = 2;
        const int thirdId = 3;
        const double high = 4D;
        const double low = 2D;
        const string query = "SELECT id, reading * 2.0 AS calibrated FROM smoke_computed_order "
            + "WHERE id > 0 ORDER BY calibrated DESC NULLS LAST, id DESC LIMIT 3";
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_computed_order (id INTEGER, reading DOUBLE)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO smoke_computed_order VALUES (1, 1.0), (2, 2.0), (3, 2.0), (4, NULL), (0, 100.0)",
            token).ConfigureAwait(false);
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token).FirstAsync(static row => row[Key] is Operator, token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(query, token).ToArrayAsync(token).ConfigureAwait(false);
        return plan[Value] is "scan, filter, top n, computed projection"
            && rows.Length == expectedRows
            && rows[0]["id"] is thirdId && rows[0][Calibration] is high
            && rows[1]["id"] is secondId && rows[1][Calibration] is high
            && rows[2]["id"] is 1 && rows[2][Calibration] is low
            && await VerifyExactKeysAsync(database, token).ConfigureAwait(false);
    }

    /// <summary>Checks exact ordering and duplicate removal for adjacent large coefficients.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="token">Cancellation token for SQL operations.</param>
    /// <returns>Whether both values survive duplicate elimination and sort correctly.</returns>
    private static async Task<bool> VerifyExactKeysAsync(Database database, CancellationToken token)
    {
        const decimal expected = 90071992547409.92M;
        const int unique = 2;
        const string term = "reading * 0.01 AS calibrated FROM smoke_decimal_keys";
        const string query = $"SELECT {term} ORDER BY calibrated LIMIT 1";
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_decimal_keys (reading BIGINT)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO smoke_decimal_keys VALUES (9007199254740993), (9007199254740992), (9007199254740992)",
            token).ConfigureAwait(false);
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token).FirstAsync(static row => row[Key] is Operator, token).ConfigureAwait(false);
        var row = await database.Current.QuerySql(query, token).SingleAsync(token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql($"SELECT DISTINCT {term}", token).ToArrayAsync(token).ConfigureAwait(false);
        return plan[Value] is "scan, top n, computed projection" && row[Calibration] is expected && rows.Length == unique;
    }
}
