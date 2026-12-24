// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite diagnostics resolve pragma functions despite same-named main-schema tables.</summary>
public sealed class LiveRealDiagnosticShadowTests
{
    /// <summary>The database schema to inspect.</summary>
    private const string Schema = "main";

    /// <summary>The deliberately false user-table diagnostic.</summary>
    private const string Shadowed = "shadowed";

    /// <summary>Storage and integrity diagnostics are not shadowed by user tables named like pragma functions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MainTablesCannotShadowPragmaFunctions()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE pragma_page_count(page_count INTEGER); INSERT INTO pragma_page_count VALUES(-1);"
            + " CREATE TABLE pragma_integrity_check(integrity_check TEXT); INSERT INTO pragma_integrity_check VALUES('shadowed');");
        var database = LiveRealFixture.Database(anchor);
        var fakePages = await database.QueryAsync(
            static command => command.CommandText = "SELECT page_count FROM main.pragma_page_count",
            null,
            static row => row.GetInt64(0),
            CancellationToken.None).SingleAsync();
        await Assert.That(fakePages).IsEqualTo(-1L);
        var fakeIntegrity = await database.QueryAsync(
            static command => command.CommandText = "SELECT integrity_check FROM main.pragma_integrity_check",
            null,
            static row => row.GetString(0),
            CancellationToken.None).SingleAsync();
        await Assert.That(fakeIntegrity).IsEqualTo(Shadowed);
        var storage = await SqliteLive.StorageAsync(database, Schema, CancellationToken.None).SingleAsync();
        await Assert.That((long)storage["page_count"]!).IsGreaterThan(0L);
        await Assert.That((long)storage["page_size"]!).IsGreaterThan(0L);
        const int maximumErrors = 10;
        var integrity = await SqliteLive.IntegrityCheckAsync(database, Schema, maximumErrors, CancellationToken.None).SingleAsync();
        await Assert.That(integrity["message"]).IsEqualTo("ok");
    }
}
