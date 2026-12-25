// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks behavior that only SQL Server has. Every test ends at once when no server is available.</summary>
public sealed class SqlServerChannelTests
{
    /// <summary>Creates a table with one row.</summary>
    private const string Setup = "CREATE TABLE items(id INTEGER PRIMARY KEY, name VARCHAR(5)); INSERT INTO items VALUES (1, 'one')";

    /// <summary>Counts the rows.</summary>
    private const string Count = "SELECT count(*) AS n FROM items";

    /// <summary>Variables last for a batch, temporary tables and settings last longer, and texts of the server are shown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsTemporaryTablesAndMessages()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, $"{Setup}; SELECT 7 AS id INTO #kept; SET LANGUAGE German");
        const string batches = "DECLARE @id int = (SELECT id FROM #kept)\nINSERT INTO items VALUES (@id, 'two')\nGO\nSELECT name FROM items WHERE id = 7";
        await Assert.That(await ChannelReader.RunAsync(channel, batches)).IsEqualTo("affected 1\nname: two");
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT @@LANGUAGE AS a")).IsEqualTo("a: Deutsch");
        await Assert.That(await ChannelReader.RunAsync(channel, "PRINT 'one; two'; RAISERROR('three', 10, 1) WITH NOWAIT")).IsEqualTo("affected 0 [one; two\nthree]");
        await Assert.That(() => ChannelReader.RunAsync(channel, "SELECT @id AS a")).Throws<DbException>().WithMessageContaining("@id");
    }

    /// <summary>SQL Server warns about missing values after the last row. The query is still a single statement.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WarningsBelongToTheirQuery()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        await using var run = new QueryRun(channel, "SELECT sum(a) AS total FROM (VALUES (1), (NULL)) AS t(a)", ExecutionOptions.Everything);
        await run.Completion;
        await Assert.That(run.Outcomes).HasSingleItem();
        await Assert.That(run.Outcomes[0].Message).Contains("Null value is eliminated");
    }

    /// <summary>A script can select another database for its editor. The editor then says so.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TellsTheSelectedDatabase()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        const string other = "tempdb";
        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, Setup);
        await Assert.That(channel.OtherDatabase).IsNull();
        _ = await ChannelReader.RunAsync(channel, $"USE {other}");
        await Assert.That(channel.OtherDatabase).IsEqualTo(other);
        await Assert.That(() => ChannelReader.RunAsync(channel, Count)).Throws<DbException>();
        await Assert.That(channel.OtherDatabase).IsEqualTo(other);
        await using var second = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(second, Count);
        await Assert.That(second.OtherDatabase).IsNull();
    }

    /// <summary>The row limit does not reach the rows that a statement stores.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LimitsOnlyResults()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        const string insert = "INSERT INTO items SELECT id + 1, name FROM items UNION ALL SELECT id + 2, name FROM items UNION ALL SELECT id + 3, name FROM items";
        var one = new ExecutionOptions(1);
        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, Setup, one);
        await Assert.That(await ChannelReader.RunAsync(channel, insert, one)).IsEqualTo("affected 3");
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT id FROM items ORDER BY id", one)).StartsWith("id: 1;2");
        await Assert.That(await ChannelReader.RunAsync(channel, "SET NOCOUNT ON; UPDATE items SET name = 'x'; SELECT @@ROWCOUNT AS n", one)).EndsWith("n: 4");
        await Assert.That(await ChannelReader.RunAsync(channel, "SELECT id FROM items ORDER BY id")).IsEqualTo("id: 1;2;3;4");
    }

    /// <summary>Transactions that start by themselves are noticed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NoticesImplicitTransaction()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, $"{Setup}; SET IMPLICIT_TRANSACTIONS ON");
        await Assert.That(channel.InTransaction).IsFalse();
        _ = await ChannelReader.RunAsync(channel, "DELETE FROM items");
        await Assert.That(channel.InTransaction).IsTrue();
        _ = await ChannelReader.RunAsync(channel, "ROLLBACK");
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await SessionReader.TextAsync(scope.Session, Count)).IsEqualTo("1");
    }

    /// <summary>A mistyped query does not end an open transaction, but an error that the server cannot continue from does.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailuresShowTheTransaction()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, $"{Setup}\nGO\nBEGIN TRANSACTION; INSERT INTO items VALUES (2, 'two')");
        await Assert.That(() => ChannelReader.RunAsync(channel, "SELECT missing FROM items")).Throws<DbException>();
        await Assert.That(channel.InTransaction).IsTrue();
        await Assert.That(await ChannelReader.RunAsync(channel, Count)).IsEqualTo("n: 2");
        await Assert.That(() => ChannelReader.RunAsync(channel, "INSERT INTO items VALUES ('x', 'three')")).Throws<DbException>();
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await ChannelReader.RunAsync(channel, Count)).IsEqualTo("n: 1");
    }

    /// <summary>A connection closed by the server is replaced, but an open transaction is never continued on another connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacesLostConnection()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.SqlServer);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await EndAsync(scope.Session, channel);
        await Assert.That(await ChannelReader.RunAsync(channel, Count)).StartsWith("n: 1 [The connection to the server was lost, so a new one was opened.");
        await Assert.That(await ChannelReader.RunAsync(channel, Count)).IsEqualTo("n: 1");
        _ = await ChannelReader.RunAsync(channel, "BEGIN TRANSACTION; DELETE FROM items");
        await EndAsync(scope.Session, channel);
        await Assert.That(() => ChannelReader.RunAsync(channel, "DELETE FROM items")).Throws<InvalidOperationException>();
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await ChannelReader.RunAsync(channel, Count)).IsEqualTo("n: 1");
    }

    /// <summary>Ends the connection of a channel from another one, and waits until the server has closed it.</summary>
    /// <param name="session">Session with another connection.</param>
    /// <param name="channel">Channel to disconnect.</param>
    /// <returns>Completion of the disconnection.</returns>
    private static async Task EndAsync(ProviderSession session, IQueryChannel channel)
    {
        var process = (await ChannelReader.RunAsync(channel, "SELECT @@SPID AS p")).Split(' ')[^1];
        _ = await SessionReader.TextAsync(
            session,
            $"""
            KILL {process};
            WHILE EXISTS (SELECT 1 FROM sys.dm_exec_sessions WHERE session_id = {process}) WAITFOR DELAY '00:00:00.05'
            """);
    }
}
