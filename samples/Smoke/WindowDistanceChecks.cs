// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks row-dependent window distances in published applications.</summary>
internal static class WindowDistanceChecks
{
    /// <summary>Verifies peer-group and fractional numeric frame offsets evaluated for each row.</summary>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">A query returned an unexpected result.</exception>
    internal static async Task VerifyAsync()
    {
        const string sql = "SELECT id, COUNT(*) OVER (ORDER BY k GROUPS BETWEEN g PRECEDING AND CURRENT ROW) AS group_count,"
            + " COUNT(*) OVER (ORDER BY k RANGE BETWEEN r PRECEDING AND CURRENT ROW) AS range_count"
            + " FROM (VALUES (1, 1.0, 0, 0.5), (2, 1.0, 1, 0.5), (3, 1.5, 1, 0.5), (4, 2.5, 2, 1.0)) t(id, k, g, r) ORDER BY id";
        long[] groupCounts = [2, 2, 3, 4];
        long[] rangeCounts = [2, 2, 3, 2];
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != groupCounts.Length)
        {
            throw new InvalidOperationException("The dynamic window distance query returned an unexpected row count.");
        }

        for (var index = 0; index < rows.Length; index++)
        {
            if (!Equals(rows[index]["id"], index + 1) || !Equals(rows[index]["group_count"], groupCounts[index])
                || !Equals(rows[index]["range_count"], rangeCounts[index]))
            {
                throw new InvalidOperationException($"The dynamic window distance query returned an unexpected result at row {index + 1}.");
            }
        }
    }
}
