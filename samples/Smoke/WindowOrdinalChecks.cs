// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks row-dependent window ordinals in published applications.</summary>
internal static class WindowOrdinalChecks
{
    /// <summary>Verifies tile counts and value positions against the current row.</summary>
    /// <param name="database">Application database.</param>
    /// <returns>Whether the window results match.</returns>
    internal static async Task<bool> VerifyAsync(Database database)
    {
        const string frame = " OVER (ORDER BY k DESC ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING)";
        const string query = $"""
            SELECT k, NTILE(n){frame} AS bucket, NTH_VALUE(v, n ORDER BY k ASC){frame} AS selected
            FROM (VALUES (1, 10, 1), (2, 20, 2), (3, 30, 6), (4, 40, 3), (5, 50, 2)) t(k, v, n) ORDER BY k
            """;
        long[] buckets = [1, 2, 3, 1, 1];
        int?[] selected = [10, 20, null, 30, 20];
        var rows = await database.Current.QuerySql(query, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != buckets.Length)
        {
            return false;
        }

        for (var index = 0; index < rows.Length; index++)
        {
            if (!Equals(rows[index]["k"], index + 1) || !Equals(rows[index]["bucket"], buckets[index]) || !Equals(rows[index]["selected"], selected[index]))
            {
                return false;
            }
        }

        return true;
    }
}
