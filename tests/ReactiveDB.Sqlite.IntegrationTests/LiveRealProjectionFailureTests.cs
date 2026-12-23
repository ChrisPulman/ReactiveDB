// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB.Tests;

/// <summary>Checks real SQLite reader cleanup when typed projection fails.</summary>
public sealed class LiveRealProjectionFailureTests
{
    /// <summary>Projector invocation that throws.</summary>
    private const int FailureCall = 2;

    /// <summary>A projector failure closes the active reader and permits a subsequent write.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProjectionFailureClosesReaderAndReleasesDatabase()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE items(id INTEGER PRIMARY KEY, value TEXT); INSERT INTO items VALUES (1,'first'),(2,'second'),(3,'third')");
        var database = LiveRealFixture.Database(anchor);
        var expected = new InvalidOperationException("projection failed");
        IDataRecord? lastRecord = null;
        var calls = 0;
        int Project(IDataRecord record)
        {
            lastRecord = record;
            calls++;
            if (calls == FailureCall)
            {
                throw expected;
            }

            return record.GetInt32(0);
        }

        var query = database.QueryAsync(
            static command => command.CommandText = "SELECT id FROM items ORDER BY id",
            null,
            Project,
            CancellationToken.None);
        await using (var cursor = query.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current).IsEqualTo(1);
            var failure = await Assert.That(async () => await cursor.MoveNextAsync()).Throws<InvalidOperationException>();
            await Assert.That(failure).IsSameReferenceAs(expected);
            await Assert.That(calls).IsEqualTo(FailureCall);
            await Assert.That(lastRecord is DbDataReader).IsTrue();
            await Assert.That(((DbDataReader)lastRecord!).IsClosed).IsTrue();
        }

        var affected = await database.ExecuteAsync(
            static command => command.CommandText = "UPDATE items SET value = 'updated' WHERE id = 2",
            null,
            CancellationToken.None);
        await Assert.That(affected).IsEqualTo(1);
        var row = await database.QueryAsync(
            static command => command.CommandText = "SELECT value FROM items WHERE id = 2",
            null,
            CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo("updated");
    }
}
