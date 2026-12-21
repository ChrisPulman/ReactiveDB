// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;
using ReactiveDB.Tests;

namespace Smoke;

/// <summary>Checks SQLite WAL snapshots in published applications.</summary>
internal static class SqliteWalChecks
{
    /// <summary>Reads the committed update and insertion from a WAL snapshot.</summary>
    /// <returns>Whether both rows contain their committed values.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        await using var database = new MemoryStream(SqliteWalFixture.Database());
        await using var wal = new MemoryStream(SqliteWalFixture.Wal());
        await using var snapshot = await SqliteSnapshot.OpenWalAsync(database, wal, true, CancellationToken.None).ConfigureAwait(false);
        var rows = new List<SqliteRow>();
        await foreach (var row in snapshot.ReadTableAsync("readings", CancellationToken.None).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        const long secondId = 2;
        const int expectedCount = 2;
        return rows.Count == expectedCount
            && rows[0].RowId == 1 && rows[0].Values is [null, "after"]
            && rows[1].RowId == secondId && rows[1].Values is [null, "second"];
    }
}
