// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks real SQLite storage metadata and freed-page accounting.</summary>
public sealed class LiveRealStorageTests
{
    /// <summary>Total allocated database pages.</summary>
    private const string PageCount = "page_count";

    /// <summary>Pages available for reuse.</summary>
    private const string FreePages = "free_pages";

    /// <summary>Populated and deleted databases match direct pragmas and retain freed pages for reuse.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StorageMatchesPragmasAndAccountsForFreedPages()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "PRAGMA auto_vacuum=NONE; PRAGMA user_version=17; PRAGMA application_id=1234;"
            + "CREATE TABLE payloads(id INTEGER PRIMARY KEY,data BLOB);"
            + "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM n WHERE i<128)"
            + " INSERT INTO payloads SELECT i,zeroblob(4096) FROM n;");
        var populated = await CheckPragmasAsync(anchor, database);
        await Assert.That(Number(populated, PageCount) > 1).IsTrue();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "DELETE FROM payloads");
        var deleted = await CheckPragmasAsync(anchor, database);
        await Assert.That(Number(deleted, PageCount)).IsEqualTo(Number(populated, PageCount));
        await Assert.That(Number(deleted, FreePages) > Number(populated, FreePages)).IsTrue();
        await Assert.That(Number(deleted, FreePages) < Number(deleted, PageCount)).IsTrue();
        var usedBefore = Number(populated, PageCount) - Number(populated, FreePages);
        var usedAfter = Number(deleted, PageCount) - Number(deleted, FreePages);
        await Assert.That(usedAfter < usedBefore).IsTrue();
    }

    /// <summary>Cross-checks every reported field against an independently executed direct PRAGMA.</summary>
    /// <param name="anchor">Actual open provider connection.</param>
    /// <param name="database">Live catalog adapter.</param>
    /// <returns>Verified storage row.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>> CheckPragmasAsync(SqliteConnection anchor, RelationalDatabase database)
    {
        var row = await SqliteLive.StorageAsync(database, "main", CancellationToken.None).SingleAsync();
        (string Key, Action<SqliteCommand> Configure)[] checks =
        [
            ("page_size", static command => command.CommandText = "PRAGMA main.page_size"),
            (PageCount, static command => command.CommandText = "PRAGMA main.page_count"),
            (FreePages, static command => command.CommandText = "PRAGMA main.freelist_count"),
            ("schema_version", static command => command.CommandText = "PRAGMA main.schema_version"),
            ("user_version", static command => command.CommandText = "PRAGMA main.user_version"),
            ("application_id", static command => command.CommandText = "PRAGMA main.application_id"),
        ];
        await Assert.That(row.Count).IsEqualTo(checks.Length);
        foreach (var check in checks)
        {
            await using var command = anchor.CreateCommand();
            check.Configure(command);
            var expected = await command.ExecuteScalarAsync(CancellationToken.None);
            await Assert.That(Number(row, check.Key)).IsEqualTo(Convert.ToInt64(expected, CultureInfo.InvariantCulture));
        }

        return row;
    }

    /// <summary>Converts provider integer carriers without narrowing.</summary>
    /// <param name="row">Storage metadata.</param>
    /// <param name="key">Numeric field name.</param>
    /// <returns>Integer metadata value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long Number(IReadOnlyDictionary<string, object?> row, string key) => Convert.ToInt64(row[key], CultureInfo.InvariantCulture);
}
