// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks behavior that only SQLite has.</summary>
public sealed class SqliteChannelTests
{
    /// <summary>Creates a table with three rows and a trigger whose body holds semicolons.</summary>
    private const string Setup = """
        CREATE TABLE items(id INTEGER PRIMARY KEY, name TEXT); CREATE TABLE log(id INTEGER);
        CREATE TRIGGER noted AFTER DELETE ON items BEGIN INSERT INTO log VALUES (old.id); INSERT INTO log VALUES (-old.id); END;
        INSERT INTO items VALUES (1, 'one'), (2, 'two'), (3, 'three');
        """;

    /// <summary>Statements are told apart even around trigger bodies, and settings last.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RunsEachStatement()
    {
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        await using var channel = scope.Session.OpenChannel();
        await Assert.That(await ChannelReader.RunAsync(channel, Setup)).IsEqualTo("affected 0\naffected 0\naffected 0\naffected 3");
        await Assert.That(await ChannelReader.RunAsync(channel, "DELETE FROM items WHERE id = 1; SELECT id FROM log ORDER BY id")).IsEqualTo("affected 1\nid: -1;1");
        await Assert.That(await ChannelReader.RunAsync(channel, "ALTER TABLE items ADD COLUMN extra TEXT; ALTER TABLE items RENAME COLUMN extra TO more")).IsEqualTo("affected 0\naffected 0");
        await Assert.That(await ChannelReader.RunAsync(channel, "PRAGMA foreign_keys = OFF; PRAGMA foreign_keys")).IsEqualTo("affected 0\nforeign_keys: 0");
        await Assert.That(await ChannelReader.RunAsync(channel, "PRAGMA foreign_keys")).IsEqualTo("foreign_keys: 0");
    }

    /// <summary>A change that returns rows takes effect even when only its first rows are kept.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsLimitedChange()
    {
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, Setup);
        await Assert.That(await ChannelReader.CountAsync(channel, "UPDATE items SET name = 'x' RETURNING id", 1)).IsEqualTo("2");
        await Assert.That(await SessionReader.TextAsync(scope.Session, "SELECT count(*) FROM items WHERE name = 'x'")).IsEqualTo("3");
    }

    /// <summary>A half-read result holds no lock after the script.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReleasesReadLock()
    {
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, Setup);
        await foreach (var outcome in channel.ExecuteAsync("SELECT * FROM items", ExecutionOptions.Everything, CancellationToken.None))
        {
            await Assert.That(outcome.Rows).IsNotNull();
        }

        await Assert.That(await SessionReader.TextAsync(scope.Session, "DELETE FROM items")).IsEqualTo("affected 3");
        await Assert.That(channel.InTransaction).IsFalse();
    }
}
