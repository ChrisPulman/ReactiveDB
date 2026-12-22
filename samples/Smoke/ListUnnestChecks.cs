// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks list table functions in the published application.</summary>
internal static class ListUnnestChecks
{
    /// <summary>Checks explicit aliases, ordinality and dependent comma list expansion.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether list expansion preserves values and long positions.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const int second = 2;
        const int third = 3;
        const long secondPosition = 2L;
        const string standalone = "SELECT u.v, u.n FROM UNNEST([1, NULL, 3]) WITH ORDINALITY AS u(v,n) ORDER BY u.n";
        var rows = await database.Current.QuerySql(standalone, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != third || rows[0]["v"] is not 1 || rows[0]["n"] is not 1L
            || rows[1]["v"] is not null || rows[1]["n"] is not secondPosition
            || rows[second]["v"] is not third || rows[second]["n"] is not (long)third)
        {
            return false;
        }

        return await DependentAsync(database).ConfigureAwait(false);
    }

    /// <summary>Verifies that positions restart for each input.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether the dependent rows match.</returns>
    private static async Task<bool> DependentAsync(Database database)
    {
        const int second = 2;
        const int third = 3;
        const long secondPosition = 2L;
        const string dependent = "SELECT t.id, u.v, u.n FROM (VALUES (1, [1, 2]), (2, [3])) AS t(id,items), "
            + "unnest(t.items) WITH ORDINALITY AS u(v,n) ORDER BY t.id, u.n";
        var expanded = await database.Current.QuerySql(dependent, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        return expanded.Length == third
            && expanded[0]["id"] is 1 && expanded[0]["v"] is 1 && expanded[0]["n"] is 1L
            && expanded[1]["id"] is 1 && expanded[1]["v"] is second && expanded[1]["n"] is secondPosition
            && expanded[second]["id"] is second && expanded[second]["v"] is third && expanded[second]["n"] is 1L;
    }
}
