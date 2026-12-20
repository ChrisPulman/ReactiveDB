// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;
using ReactiveDB.Tests;

namespace Smoke;

/// <summary>Native AOT checks for SQLite WITHOUT ROWID snapshots.</summary>
internal static class SqliteIndexChecks
{
    /// <summary>Reads physical records from a composite primary key table.</summary>
    /// <returns>Whether all records match in index order.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        await using var stream = new MemoryStream(SqliteIndexFixtures.Small());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None).ConfigureAwait(false);
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var row in snapshot.ReadWithoutRowIdAsync("events", CancellationToken.None).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        const long second = 2;
        const int expectedCount = 3;
        return rows.Count == expectedCount
            && rows[0] is [1L, second, "v2"]
            && rows[1] is [1L, 1L, "v1"]
            && rows[2] is [second, 1L, "v1"];
    }
}
