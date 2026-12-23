// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks real SQLite streaming cancellation and subsequent connection availability.</summary>
public sealed class LiveRealCancellationTests
{
    /// <summary>Cancels a suspended stream then writes and reads through the same database facade.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancelBetweenRowsThenReuseDatabase()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE readings(id INTEGER PRIMARY KEY, value TEXT); INSERT INTO readings VALUES (1,'one'),(2,'two'),(3,'three');");
        using var cancellation = new CancellationTokenSource();
        var query = database.QueryAsync(static command => command.CommandText = "SELECT id, value FROM readings ORDER BY id", null, cancellation.Token);
        await using (var cursor = query.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current["id"]).IsEqualTo(1L);
            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        var affected = await database.ExecuteAsync(
            static command => command.CommandText = "INSERT INTO readings VALUES (4,'after cancellation')",
            null,
            CancellationToken.None);
        await Assert.That(affected).IsEqualTo(1);
        var rows = await database.QueryAsync(
            static command => command.CommandText = "SELECT id, value FROM readings ORDER BY id",
            null,
            CancellationToken.None).ToArrayAsync();
        const int count = 4;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[^1]["id"]).IsEqualTo((long)count);
        await Assert.That(rows[^1]["value"]).IsEqualTo("after cancellation");
    }
}
