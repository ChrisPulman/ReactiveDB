// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks behavior that only PostgreSQL has. Every test ends at once when no server is available.</summary>
public sealed class PostgreSqlChannelTests
{
    /// <summary>Creates a table and a function that writes to it.</summary>
    private const string Setup = """
        CREATE TABLE log(id INTEGER);
        CREATE FUNCTION note(id INTEGER) RETURNS INTEGER LANGUAGE plpgsql AS $$ BEGIN INSERT INTO log VALUES (id); RETURN id; END; $$;
        """;

    /// <summary>Calls the function for more rows than the limit.</summary>
    private const string Writing = "SELECT note(i) AS n FROM generate_series(1, 5000) AS s(i)";

    /// <summary>Counts what the function wrote.</summary>
    private const string Written = "SELECT count(*) AS n FROM log";

    /// <summary>Rows kept by the limit checks.</summary>
    private const int Limit = 10;

    /// <summary>A query whose function writes is completed even when only its first rows are kept.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CompletesWritingQuery()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, Setup);
        await Assert.That(await ChannelReader.CountAsync(channel, Writing, Limit)).IsEqualTo("11");
        await Assert.That(await ChannelReader.RunAsync(channel, Written)).IsEqualTo("n: 5000");
        _ = await ChannelReader.RunAsync(channel, "BEGIN; INSERT INTO log VALUES (0)");
        await Assert.That(await ChannelReader.CountAsync(channel, Writing, Limit)).IsEqualTo("11");
        await Assert.That(await ChannelReader.RunAsync(channel, Written)).IsEqualTo("n: 10001");
        await Assert.That(await ChannelReader.CountAsync(channel, "SELECT * FROM generate_series(1, 100000000)", Limit)).IsEqualTo("11");
        _ = await ChannelReader.RunAsync(channel, "COMMIT");
        await Assert.That(await SessionReader.TextAsync(scope.Session, Written)).IsEqualTo("10001");
    }

    /// <summary>A mistyped query does not end an open transaction, but a failed change does.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedQueryKeepsTransaction()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        _ = await ChannelReader.RunAsync(channel, Setup);
        _ = await ChannelReader.RunAsync(channel, "BEGIN; INSERT INTO log VALUES (1)");
        await Assert.That(() => ChannelReader.RunAsync(channel, "SELECT missing FROM log")).Throws<DbException>();
        await Assert.That(await ChannelReader.RunAsync(channel, Written)).IsEqualTo("n: 1");
        await Assert.That(() => ChannelReader.RunAsync(channel, "INSERT INTO log VALUES ('x')")).Throws<DbException>();
        await Assert.That(channel.InTransaction).IsTrue();
        await Assert.That(() => ChannelReader.RunAsync(channel, Written)).Throws<DbException>();
        _ = await ChannelReader.RunAsync(channel, "ROLLBACK");
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await ChannelReader.RunAsync(channel, Written)).IsEqualTo("n: 0");
    }

    /// <summary>Notices are shown with the statement that caused them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsNotices()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        await using var channel = scope.Session.OpenChannel();
        await Assert.That(await ChannelReader.RunAsync(channel, "DO $$ BEGIN RAISE NOTICE 'one; two'; RAISE WARNING 'three'; END $$")).IsEqualTo("affected 0 [NOTICE: one; two\nWARNING: three]");
        await Assert.That(await ChannelReader.RunAsync(channel, "DROP TABLE IF EXISTS missing")).Contains("does not exist, skipping");
    }

    /// <summary>A connection closed by the server is replaced, but an open transaction is never continued on another connection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacesLostConnection()
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        const string alive = "SELECT 1 AS a";
        await using var channel = scope.Session.OpenChannel();
        _ = await SessionReader.TextAsync(scope.Session, Setup);
        await EndAsync(scope.Session, channel);
        await Assert.That(await ChannelReader.RunAsync(channel, alive)).StartsWith("a: 1 [The connection to the server was lost, so a new one was opened.");
        await Assert.That(await ChannelReader.RunAsync(channel, alive)).IsEqualTo("a: 1");
        _ = await ChannelReader.RunAsync(channel, "BEGIN; INSERT INTO log VALUES (1)");
        await EndAsync(scope.Session, channel);
        await Assert.That(() => ChannelReader.RunAsync(channel, "INSERT INTO log VALUES (2)")).Throws<InvalidOperationException>();
        await Assert.That(channel.InTransaction).IsFalse();
        await Assert.That(await ChannelReader.RunAsync(channel, Written)).IsEqualTo("n: 0");
    }

    /// <summary>Ends the connection of a channel from another one.</summary>
    /// <param name="session">Session with another connection.</param>
    /// <param name="channel">Channel to disconnect.</param>
    /// <returns>Completion of the disconnection.</returns>
    private static async Task EndAsync(ProviderSession session, IQueryChannel channel)
    {
        var process = (await ChannelReader.RunAsync(channel, "SELECT pg_backend_pid() AS p")).Split(' ')[^1];
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT pg_terminate_backend({process}, 5000)")).IsEqualTo("true");
    }
}
