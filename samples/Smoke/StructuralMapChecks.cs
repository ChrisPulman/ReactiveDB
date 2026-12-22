// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks recursive map promotion through the published Native AOT SQL API.</summary>
internal static class StructuralMapChecks
{
    /// <summary>Checks set-operation declarations and map concatenation collision precedence.</summary>
    /// <returns>Completion of map promotion verification.</returns>
    /// <exception cref="InvalidOperationException">Map declarations or promoted values are incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const long promotedKey = 1L;
        const double firstValue = 2D;
        const double replacementValue = 3.5D;
        const int expectedRows = 2;
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE narrow_maps (m MAP(INTEGER, INTEGER))", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE TABLE wide_maps (m MAP(BIGINT, DOUBLE))", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO narrow_maps SELECT map([1],[2])", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("INSERT INTO wide_maps SELECT map([1],[3.5])", token).ConfigureAwait(false);
        _ = await database.ExecuteSqlAsync("CREATE TABLE promoted_maps AS SELECT m FROM narrow_maps UNION ALL SELECT m FROM wide_maps", token).ConfigureAwait(false);
        var declaration = await database.Current.QuerySql(
            "SELECT data_type FROM information_schema.columns WHERE table_name = 'promoted_maps' AND column_name = 'm'",
            token).SingleAsync().ConfigureAwait(false);
        var rows = await database.Current.QuerySql(
            "SELECT map_keys(m)[1] AS k, map_values(m)[1] AS v FROM promoted_maps ORDER BY v",
            token).ToArrayAsync(token).ConfigureAwait(false);
        var combined = await database.Current.QuerySql(
            "SELECT map_keys(m)[1] AS k, map_values(m)[1] AS v FROM "
            + "(SELECT map_concat(a.m,b.m) AS m FROM narrow_maps a CROSS JOIN wide_maps b) merged",
            token).SingleAsync().ConfigureAwait(false);
        if (declaration["data_type"] is not "MAP(BIGINT, DOUBLE)" || rows.Length != expectedRows
            || rows[0]["k"] is not promotedKey || rows[1]["k"] is not promotedKey
            || rows[0]["v"] is not firstValue || rows[1]["v"] is not replacementValue
            || combined["k"] is not promotedKey || combined["v"] is not replacementValue)
        {
            throw new InvalidOperationException("Native map promotion smoke failed.");
        }
    }
}
