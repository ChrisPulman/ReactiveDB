// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises actual SQLite UPSERT RETURNING through transaction-scoped streamed queries.</summary>
public sealed class LiveRealUpsertReturningTests
{
    /// <summary>Streams both conflict-update and insert results, retains detached rows and verifies committed values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StreamsUpdatedAndInsertedRowsThenCommits()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        await LiveRealFixture.ExecuteAsync(anchor, static command =>
            command.CommandText = "CREATE TABLE telemetry (id INTEGER PRIMARY KEY, reading INTEGER NOT NULL); INSERT INTO telemetry VALUES (1, 5)");
        const long updated = 12;
        const long inserted = 3;
        const long increment = 7;
        const int rowCount = 2;
        const long insertedId = 2;
        const string readingColumn = "reading";
        var returned = new Dictionary<long, IReadOnlyDictionary<string, object?>>();
        await database.TransactionAsync(
            async (session, token) =>
            {
                var rows = session.QueryAsync(
                    static command => command.CommandText = """
                        INSERT INTO telemetry (id, reading) VALUES (1, @increment), (2, @new)
                        ON CONFLICT(id) DO UPDATE SET reading = telemetry.reading + excluded.reading
                        RETURNING id, reading
                        """,
                    new Dictionary<string, object?> { ["@increment"] = increment, ["@new"] = inserted },
                    token);
                await foreach (var row in rows)
                {
                    returned.Add((long)row["id"]!, row);
                }

                await Assert.That(returned.Count).IsEqualTo(rowCount);
                await Assert.That(returned[1][readingColumn]).IsEqualTo(updated);
                await Assert.That(returned[insertedId][readingColumn]).IsEqualTo(inserted);
                var count = await session.QueryAsync(
                    static command => command.CommandText = "SELECT COUNT(*) FROM telemetry",
                    null,
                    static record => record.GetInt64(0),
                    token).SingleAsync(token);
                await Assert.That(count).IsEqualTo((long)rowCount);
            },
            CancellationToken.None);

        var committed = await database.QueryAsync(
            static command => command.CommandText = "SELECT id, reading FROM telemetry ORDER BY id",
            null,
            static record => (record.GetInt64(0), record.GetInt64(1)),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(committed.Length).IsEqualTo(rowCount);
        await Assert.That(committed[0]).IsEqualTo((1L, updated));
        await Assert.That(committed[1]).IsEqualTo((insertedId, inserted));
        await Assert.That(returned[1][readingColumn]).IsEqualTo(updated);
        await Assert.That(returned[insertedId][readingColumn]).IsEqualTo(inserted);
    }
}
