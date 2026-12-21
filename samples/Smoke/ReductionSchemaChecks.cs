// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks aggregate and window declarations in empty created tables.</summary>
internal static class ReductionSchemaChecks
{
    /// <summary>Creates empty results and verifies their persisted column types.</summary>
    /// <returns>Whether both tables are empty and preserve the expected types.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE reduction_source (n INTEGER, label VARCHAR)", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE reduction_empty AS SELECT SUM(n) AS total, AVG(n) AS mean FROM reduction_source GROUP BY n",
            token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE window_empty AS SELECT ROW_NUMBER() OVER (ORDER BY n) AS position, "
            + "LAG(label) OVER (ORDER BY n) AS previous FROM reduction_source",
            token).ConfigureAwait(false);

        var reductions = await database.Current.QuerySql("DESCRIBE reduction_empty", token).ToArrayAsync().ConfigureAwait(false);
        var windows = await database.Current.QuerySql("DESCRIBE window_empty", token).ToArrayAsync().ConfigureAwait(false);
        var reductionRows = await database.Current.QuerySql("SELECT * FROM reduction_empty", token).ToArrayAsync().ConfigureAwait(false);
        var windowRows = await database.Current.QuerySql("SELECT * FROM window_empty", token).ToArrayAsync().ConfigureAwait(false);
        const int expectedColumns = 2;
        return reductionRows.Length == 0 && windowRows.Length == 0
            && reductions.Length == expectedColumns && windows.Length == expectedColumns
            && HasColumn(reductions, "total", "HUGEINT") && HasColumn(reductions, "mean", "DOUBLE")
            && HasColumn(windows, "position", "BIGINT") && HasColumn(windows, "previous", "VARCHAR");
    }

    /// <summary>Finds a named column with the expected declared type.</summary>
    /// <param name="columns">Rows returned by DESCRIBE.</param>
    /// <param name="name">Expected column name.</param>
    /// <param name="type">Expected declared SQL type.</param>
    /// <returns>Whether the declaration matches.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasColumn(IReadOnlyDictionary<string, object?>[] columns, string name, string type) =>
        Array.Exists(columns, row => Equals(row["column_name"], name) && Equals(row["column_type"], type));
}
