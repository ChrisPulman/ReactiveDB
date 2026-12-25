// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks behavior that only MySQL and MariaDB have. Every test ends at once when no server is available.</summary>
public sealed class MySqlChannelTests
{
    /// <summary>Creates a table with one row.</summary>
    private const string Setup = "CREATE TABLE items(id INTEGER PRIMARY KEY, name VARCHAR(5)); INSERT INTO items VALUES (1, 'one')";

    /// <summary>Counts the rows.</summary>
    private const string Count = "SELECT count(*) AS n FROM items";

    /// <summary>Scripts can use variables, warnings are shown, and settings last.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsVariablesAndWarnings()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.MySql);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, $"{Setup}; SET @id := 7; SET SESSION sql_mode = ''");
        await Assert.That(await ChannelReader.RunAsync(channel, "INSERT INTO items VALUES (@id, 'too long')")).StartsWith("affected 1 [Warning: Data truncated for column 'name'");
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT name FROM items WHERE id = @id")).IsEqualTo("name: too l");
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT 1/0 AS a")).IsEqualTo("a: NULL\naffected 0 [Warning: Division by 0]").Or.IsEqualTo("a: NULL");
    }

    /// <summary>The row limit reaches neither stored rows nor the plan that EXPLAIN shows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LimitsOnlyResults()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.MySql);
        if (scope is null)
        {
            return;
        }

        const string insert = "INSERT INTO items SELECT id + 1, name FROM items UNION ALL SELECT id + 2, name FROM items UNION ALL SELECT id + 3, name FROM items";
        var one = new ExecutionOptions(1);
        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, Setup, one);
        await Assert.That(await ChannelReader.RunAsync(channel, insert, one)).IsEqualTo("affected 3");
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT id FROM items ORDER BY id", one)).IsEqualTo("id: 1;2");
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT @@sql_select_limit AS n", one)).IsEqualTo("n: 2");
        await Assert.That(await ChannelReader.RunAsync(channel, "EXPLAIN SELECT @@sql_select_limit", one)).Contains("SIMPLE");
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT id FROM items ORDER BY id")).IsEqualTo("id: 1;2;3;4");
    }

    /// <summary>Transactions that start by themselves are noticed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NoticesImplicitTransaction()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.MySql);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, $"{Setup}; SET autocommit = 0");
        await Assert.That(channel.InTransaction).IsFalse();
        _ = await ChannelReader.RunAsync(channel, "DELETE FROM items");
        await Assert.That(channel.InTransaction).IsTrue();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("1");
    }

    /// <summary>A connection closed by the server is replaced, but an open transaction is never continued on another connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacesLostConnection()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.MySql);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await EndAsync(scope.Session, channel);
        await Assert.That(await ChannelReader.RunAsync(channel, Count)).StartsWith("n: 1 [The connection to the server was lost, so a new one was opened.");
        _ = await ChannelReader.RunAsync(channel, "START TRANSACTION; DELETE FROM items");
        await EndAsync(scope.Session, channel);
        await Assert.That(() => ChannelReader.RunAsync(channel, "DELETE FROM items")).Throws<InvalidOperationException>();
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await ChannelReader.RunAsync(channel, Count)).IsEqualTo("n: 1");
    }

    /// <summary>Ends the connection of a channel from another one.</summary>
    /// <param name="session">Session with another connection.</param>
    /// <param name="channel">Channel to disconnect.</param>
    /// <returns>Completion of the disconnection.</returns>
    private static async Task EndAsync(ProviderSession session, IQueryChannel channel)
    {
        var process = (await ChannelReader.RunAsync(channel, "SELECT connection_id() AS p")).Split(' ')[^1];
        _ = await SessionReader.TextAsync(session, $"KILL {process}");
    }
}
