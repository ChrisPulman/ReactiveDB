// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks documented live table-and-view discovery against the real SQLite catalog.</summary>
public sealed class LiveRealTableDiscoveryTests
{
    /// <summary>Requested SQLite schema.</summary>
    private const string SchemaName = "main";

    /// <summary>Binary-name ordering includes internal tables rather than silently filtering them.</summary>
    private static readonly string[] ExpectedNames = ["Alpha", "beta_view", "sqlite_sequence", "zeta"];

    /// <summary>Catalog relation kinds corresponding to the ordered names.</summary>
    private static readonly string[] ExpectedKinds = ["table", "view", "table", "table"];

    /// <summary>Discovery includes views and the real internal sequence table but excludes indexes and triggers.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TablesAndViewsIncludeInternalSequenceInBinaryNameOrder()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = """
            CREATE TABLE Alpha (id INTEGER PRIMARY KEY, value TEXT);
            CREATE TABLE zeta (id INTEGER PRIMARY KEY AUTOINCREMENT);
            CREATE VIEW beta_view AS SELECT id FROM Alpha;
            CREATE INDEX alpha_index ON Alpha(value);
            CREATE TRIGGER alpha_trigger AFTER INSERT ON Alpha BEGIN SELECT 1; END;
            """);
        var database = LiveRealFixture.Database(anchor);
        var rows = await SqliteLive.TablesAsync(database, SchemaName, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedNames.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["schema"]).IsEqualTo(SchemaName);
            await Assert.That(rows[index]["name"]).IsEqualTo(ExpectedNames[index]);
            await Assert.That(rows[index]["type"]).IsEqualTo(ExpectedKinds[index]);
            await Assert.That(string.IsNullOrWhiteSpace((string?)rows[index]["sql"])).IsFalse();
        }
    }
}
