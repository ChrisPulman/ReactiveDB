// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQLite composite foreign-key metadata using the real provider.</summary>
public sealed class LiveRealCompositeForeignKeyTests
{
    /// <summary>Lists paired key columns and referential actions in declared order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompositeKeyColumnsAndActions()
    {
        const int keyColumns = 2;
        const string id = "id";
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            """
            CREATE TABLE parents(region TEXT, id INTEGER, PRIMARY KEY(region,id));
            CREATE TABLE "child orders"(region TEXT, parent_id INTEGER,
                FOREIGN KEY(region,parent_id) REFERENCES parents(region,id) ON UPDATE CASCADE ON DELETE SET NULL);
            """);
        var database = LiveRealFixture.Database(anchor);
        var keys = await SqliteLive.ForeignKeysAsync(database, "child orders", "main", CancellationToken.None).ToArrayAsync();
        await Assert.That(keys.Length).IsEqualTo(keyColumns);
        await Assert.That(Convert.ToInt64(keys[0][id])).IsEqualTo(0L);
        await Assert.That(Convert.ToInt64(keys[1][id])).IsEqualTo(0L);
        await Assert.That(Convert.ToInt64(keys[0]["seq"])).IsEqualTo(0L);
        await Assert.That(Convert.ToInt64(keys[1]["seq"])).IsEqualTo(1L);
        await Assert.That(keys[0]["table"]).IsEqualTo("parents");
        await Assert.That(keys[1]["table"]).IsEqualTo("parents");
        await Assert.That(keys[0]["from"]).IsEqualTo("region");
        await Assert.That(keys[0]["to"]).IsEqualTo("region");
        await Assert.That(keys[1]["from"]).IsEqualTo("parent_id");
        await Assert.That(keys[1]["to"]).IsEqualTo(id);
        foreach (var key in keys)
        {
            await Assert.That(key["on_update"]).IsEqualTo("CASCADE");
            await Assert.That(key["on_delete"]).IsEqualTo("SET NULL");
        }
    }
}
