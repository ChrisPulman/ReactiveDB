// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using Microsoft.Data.Sqlite;

namespace ReactiveDB.Tests;

/// <summary>Checks independently owned live SQLite readers.</summary>
public sealed class LiveRealConcurrentReadersTests
{
    /// <summary>Projected column name.</summary>
    private const string Value = "value";

    /// <summary>Second item in either ordering.</summary>
    private const long Middle = 2;

    /// <summary>Third item in ascending order.</summary>
    private const long Last = 3;

    /// <summary>Two readers remain usable in interleaved order after one is disposed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IndependentConnections_InterleaveAndDisposeSeparately()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText =
            "CREATE TABLE items (value INTEGER NOT NULL); INSERT INTO items VALUES (1),(2),(3)");
        List<SqliteConnection> connections = [];
        var database = SqliteLive.Connect(() =>
        {
            var connection = new SqliteConnection(anchor.ConnectionString);
            connections.Add(connection);
            return connection;
        });
        var ascending = database.QueryAsync(static command => command.CommandText = "SELECT value FROM items ORDER BY value ASC", null, CancellationToken.None);
        var descending = database.QueryAsync(
            static command => command.CommandText = "SELECT value FROM items ORDER BY value DESC",
            null,
            static row => row.GetInt64(0),
            CancellationToken.None);
        await using var first = ascending.GetAsyncEnumerator();
        await using var second = descending.GetAsyncEnumerator();
        await Assert.That(connections.Count).IsEqualTo(0);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current[Value]).IsEqualTo(1L);
        await Assert.That(connections.Count).IsEqualTo(1);
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(second.Current).IsEqualTo(Last);
        const int connectionCount = 2;
        await Assert.That(connections.Count).IsEqualTo(connectionCount);
        await Assert.That(ReferenceEquals(connections[0], connections[1])).IsFalse();
        await Assert.That(connections[0].State).IsEqualTo(ConnectionState.Open);
        await Assert.That(connections[1].State).IsEqualTo(ConnectionState.Open);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current[Value]).IsEqualTo(Middle);
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(second.Current).IsEqualTo(Middle);
        await first.DisposeAsync();
        await Assert.That(connections[0].State).IsEqualTo(ConnectionState.Closed);
        await Assert.That(connections[1].State).IsEqualTo(ConnectionState.Open);
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(second.Current).IsEqualTo(1L);
        await Assert.That(await second.MoveNextAsync()).IsFalse();
        await Assert.That(connections[1].State).IsEqualTo(ConnectionState.Closed);
    }
}
