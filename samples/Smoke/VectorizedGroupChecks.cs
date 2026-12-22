// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks filtered mixed-key aggregation in published applications.</summary>
internal static class VectorizedGroupChecks
{
    /// <summary>Plan attribute name column.</summary>
    private const string ExplainKey = "explain_key";

    /// <summary>Plan attribute value column.</summary>
    private const string ExplainValue = "explain_value";

    /// <summary>Attribute listing batch operators.</summary>
    private const string Vectorized = "vectorized";

    /// <summary>Verifies the plan and grouped results, including null keys and values.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether the plan and results match.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const string Label = "label";
        const string Total = "total";
        const long Pair = 2L;
        const decimal PairTotal = 2M;
        const decimal MissingKeyTotal = 4M;
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_groups (k INTEGER, label VARCHAR, amount INTEGER, included INTEGER)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO smoke_groups VALUES (1, 'a', 2, 1), (1, 'a', NULL, 1), (NULL, 'a', 4, 1), (1, NULL, NULL, 1), (1, 'a', 99, 0)", token).ConfigureAwait(false);
        const string query = "SELECT k, label, COUNT(*) AS n, COUNT(amount) AS c, SUM(amount) AS total FROM smoke_groups WHERE included = 1 GROUP BY k, label";
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token).FirstAsync(static row => row[ExplainKey] is Vectorized, token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(query, token).ToArrayAsync(token).ConfigureAwait(false);
        return plan[ExplainValue] is "scan, filter, grouped aggregate"
            && rows.Length == 3
            && Array.Exists(rows, static row => row["k"] is 1 && row[Label] is "a" && row["n"] is Pair && row["c"] is 1L && row[Total] is PairTotal)
            && Array.Exists(rows, static row => row["k"] is null && row[Label] is "a" && row["n"] is 1L && row["c"] is 1L && row[Total] is MissingKeyTotal)
            && Array.Exists(rows, static row => row["k"] is 1 && row[Label] is null && row["n"] is 1L && row["c"] is 0L && row[Total] is null)
            && await VerifyDoubleGroupsAsync(database, token).ConfigureAwait(false)
            && await VerifyNarrowIntegerGroupsAsync(database, token).ConfigureAwait(false)
            && await VectorizedAggregateFilterChecks.VerifyAsync(database, token).ConfigureAwait(false);
    }

    /// <summary>Checks narrow integer group keys retain their types and values.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="token">Cancellation token for SQL operations.</param>
    /// <returns>Whether the plan and grouped results match.</returns>
    private static async Task<bool> VerifyNarrowIntegerGroupsAsync(Database database, CancellationToken token)
    {
        const string Unsigned = "unsigned_key";
        const string Signed = "signed_key";
        const long Pair = 2L;
        const uint SmallKey = 5U;
        const uint LargeKey = uint.MaxValue;
        const sbyte NegativeKey = sbyte.MinValue;
        const sbyte PositiveKey = sbyte.MaxValue;
        const int ExpectedGroups = 3;
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_narrow_groups (unsigned_key UINTEGER, signed_key TINYINT)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO smoke_narrow_groups VALUES (4294967295, -128), (4294967295, -128), "
            + "(5, 127), (NULL, NULL)", token).ConfigureAwait(false);
        const string query = "SELECT unsigned_key, signed_key, COUNT(*) AS n FROM smoke_narrow_groups GROUP BY unsigned_key, signed_key";
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token).FirstAsync(static row => row[ExplainKey] is Vectorized, token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(query, token).ToArrayAsync(token).ConfigureAwait(false);
        return plan[ExplainValue] is "scan, grouped aggregate"
            && rows.Length == ExpectedGroups
            && Array.Exists(rows, static row => row[Unsigned] is LargeKey && row[Signed] is NegativeKey && row["n"] is Pair)
            && Array.Exists(rows, static row => row[Unsigned] is SmallKey && row[Signed] is PositiveKey && row["n"] is 1L)
            && Array.Exists(rows, static row => row[Unsigned] is null && row[Signed] is null && row["n"] is 1L);
    }

    /// <summary>Checks nullable double grouping keys and distinct double values in the vectorized plan.</summary>
    /// <param name="database">Application database.</param>
    /// <param name="token">Cancellation token for SQL operations.</param>
    /// <returns>Whether the plan and grouped counts match.</returns>
    private static async Task<bool> VerifyDoubleGroupsAsync(Database database, CancellationToken token)
    {
        const double FirstKey = 1.5;
        const double SecondKey = 2.5;
        const long FourRows = 4L;
        const long TwoRows = 2L;
        const long TwoDistinct = 2L;
        const int ExpectedGroups = 3;
        _ = await database.ExecuteSqlAsync("CREATE TABLE smoke_double_groups (k DOUBLE, value DOUBLE)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO smoke_double_groups VALUES (1.5, 4.5), (1.5, 4.5), (1.5, 7.5), (1.5, NULL), "
            + "(NULL, 2.5), (NULL, NULL), (2.5, NULL)", token).ConfigureAwait(false);
        const string DistinctValues = "distinct_values";
        const string query = "SELECT k, COUNT(*) AS n, COUNT(DISTINCT value) AS distinct_values FROM smoke_double_groups GROUP BY k";
        var plan = await database.Current.QuerySql($"EXPLAIN {query}", token).FirstAsync(static row => row[ExplainKey] is Vectorized, token).ConfigureAwait(false);
        var rows = await database.Current.QuerySql(query, token).ToArrayAsync(token).ConfigureAwait(false);
        return plan[ExplainValue] is "scan, grouped aggregate"
            && rows.Length == ExpectedGroups
            && Array.Exists(rows, static row => row["k"] is FirstKey && row["n"] is FourRows && row[DistinctValues] is TwoDistinct)
            && Array.Exists(rows, static row => row["k"] is null && row["n"] is TwoRows && row[DistinctValues] is 1L)
            && Array.Exists(rows, static row => row["k"] is SecondKey && row["n"] is 1L && row[DistinctValues] is 0L);
    }
}
