// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Checks databases attached to a session, and several editors on one file.</summary>
public sealed class NativeAttachmentTests
{
    /// <summary>Name of the attached database.</summary>
    private const string Alias = "o";

    /// <summary>Creates a table in either database.</summary>
    private const string Setup = "CREATE TABLE t (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO t VALUES (1, 'x')";

    /// <summary>Statement that a connection with attachments rejects.</summary>
    private const string PreparedWrite = "PREPARE w AS INSERT INTO t VALUES ($1, $2)";

    /// <summary>Commits made while queries run.</summary>
    private const int Commits = 60;

    /// <summary>Attachments made in one editor are visible in all of them and in the explorer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AttachesForEveryEditor()
    {
        using var directory = new TemporaryDirectory();
        var other = await CreateAsync(directory, "other.dbrx");
        await using var session = await OpenAsync(directory, "main.dbrx", true);
        await using var first = session.OpenChannel();
        await using var second = session.OpenChannel();
        _ = await ScriptReader.RunAsync(second, Setup);
        await Assert.That(await ScriptReader.RunAsync(second, PreparedWrite)).IsEqualTo("affected 0");
        await Assert.That(await ScriptReader.MessageAsync(first, $"ATTACH '{other}' AS {Alias}")).Contains(other);
        await Assert.That(await ScriptReader.RunAsync(second, $"SELECT a.name, b.name AS other FROM t a JOIN {Alias}.t b ON a.id = b.id")).IsEqualTo("x|x");
        await Assert.That(await ScriptReader.RunAsync(second, "EXECUTE w(2, 'y'); SELECT count(*) AS n FROM t")).IsEqualTo("affected 1 / 2");
        await Assert.That(await ScriptReader.RunAsync(first, $"INSERT INTO {Alias}.t VALUES (5, 'five'); CREATE INDEX ti ON {Alias}.t (name)")).IsEqualTo("affected 1 / affected 0");
        var schema = await AttachedSchemaAsync(session);
        await Assert.That((await SessionReader.ItemsAsync(session, schema)).Keys).Contains("t");
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(*) AS n FROM {Alias}.t")).IsEqualTo("2");
        _ = await ScriptReader.RunAsync(first, $"DETACH {Alias}");
        await Assert.That(session.Attachments.Items.Count).IsEqualTo(0);
        await Assert.That(() => ScriptReader.RunAsync(second, $"SELECT * FROM {Alias}.t")).Throws<Exception>();
        await using var reopened = await OpenAsync(directory, "other.dbrx", false);
        await Assert.That(await SessionReader.TextAsync(reopened, "SELECT id FROM t ORDER BY id")).IsEqualTo("1;5");
    }

    /// <summary>Scripts and transactions use the database that the editor selected, and leave it when it is detached.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UsesSelectedDatabase()
    {
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        await using var other = session.OpenChannel();
        _ = await session.AttachAsync(Alias, ":memory:", false, CancellationToken.None);
        _ = await ScriptReader.RunAsync(channel, $"USE {Alias}; {Setup}; CREATE SEQUENCE s; {PreparedWrite}");
        await Assert.That(await ScriptReader.RunAsync(channel, "BEGIN; INSERT INTO t VALUES (2, 'two'); COMMIT; EXECUTE w(3, 'three'); SELECT nextval('s') AS v; SELECT count(*) AS n FROM t"))
            .IsEqualTo("affected 0 / affected 1 / affected 0 / affected 1 / 1 / 3");
        await Assert.That(() => ScriptReader.RunAsync(other, "SELECT * FROM t")).Throws<Exception>();
        await Assert.That(await ScriptReader.RunAsync(other, $"SELECT count(*) AS n FROM {Alias}.main.t")).IsEqualTo("3");
        await Assert.That(() => ScriptReader.RunAsync(other, $"BEGIN; INSERT INTO {Alias}.t VALUES (9, 'z'); COMMIT")).Throws<InvalidOperationException>().WithMessageContaining("USE");
        await session.DetachAsync(Alias, CancellationToken.None);
        await Assert.That(await ScriptReader.RunAsync(channel, "SELECT current_database() AS d")).IsEqualTo("reactivedb");
    }

    /// <summary>A database attached read-only cannot be changed through any editor or import.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadOnlyAttachmentIsProtected()
    {
        using var directory = new TemporaryDirectory();
        var path = await CreateAsync(directory, "locked.dbrx");
        await using var session = SourceFactory.CreateMemory(1);
        await using var channel = session.OpenChannel();
        _ = await ScriptReader.RunAsync(channel, $"ATTACH '{path}' AS {Alias} (READ_ONLY)");
        await Assert.That(await ScriptReader.RunAsync(channel, $"SELECT name FROM {Alias}.t")).IsEqualTo("x");
        await Assert.That(() => ScriptReader.RunAsync(channel, $"DELETE FROM {Alias}.t")).Throws<InvalidOperationException>().WithMessageContaining("read-only");
        await Assert.That(() => ScriptReader.RunAsync(channel, $"USE {Alias}; CREATE SEQUENCE s")).Throws<InvalidOperationException>().WithMessageContaining("read-only");
        await Assert.That((await AttachedSchemaAsync(session)).IsReadOnly).IsTrue();
    }

    /// <summary>A database that another session has open can be attached without closing it afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AttachesOpenSession()
    {
        await using var owner = SourceFactory.CreateMemory(1);
        _ = await SessionReader.TextAsync(owner, Setup);
        await using (var session = SourceFactory.CreateMemory(1))
        {
            _ = await session.AttachAsync(Alias, owner, false, CancellationToken.None);
            await Assert.That(await SessionReader.TextAsync(session, $"INSERT INTO {Alias}.t VALUES (2, 'y'); SELECT count(*) AS n FROM {Alias}.t")).IsEqualTo("2");
            await Assert.That(() => session.AttachAsync("main", owner, false, CancellationToken.None).AsTask()).Throws<ArgumentException>().WithMessageContaining("reserved");
            await Assert.That(() => session.AttachAsync(Alias, owner, false, CancellationToken.None).AsTask()).Throws<ArgumentException>().WithMessageContaining("already");
        }

        await Assert.That(await SessionReader.TextAsync(owner, "SELECT count(*) AS n FROM t")).IsEqualTo("2");
    }

    /// <summary>Readers stay current through commits from interface channels and from a writer outside the interface.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SurvivesSteadyCommits()
    {
        const int writerCount = 3;
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(directory, "busy.dbrx", true);
        _ = await SessionReader.TextAsync(session, "CREATE TABLE t (id INTEGER, source VARCHAR)");
        long latest = 0;
        using var subscription = session.Changes.Subscribe(new ActionObserver(version => latest = Math.Max(latest, version)));
        var channelWriters = Task.WhenAll(
            Task.Run(() => InsertAsync(session, "INSERT INTO t VALUES (1, 'editor')")),
            Task.Run(() => InsertAsync(session, "INSERT INTO t VALUES (2, 'returning') RETURNING id")));
        var outsideWriter = Task.Run(async () =>
        {
            await channelWriters;
            await InsertOutsideAsync(session);
        });
        var writers = Task.WhenAll(channelWriters, outsideWriter);
        await using var reader = session.OpenChannel();
        while (!writers.IsCompleted)
        {
            await Assert.That(await ScriptReader.RunAsync(reader, "SELECT count(*) >= 0 AS ok FROM t")).IsEqualTo("true");
        }

        await writers;
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*) AS n FROM t")).IsEqualTo($"{Commits * writerCount}");
        await Assert.That(SpinWait.SpinUntil(() => Volatile.Read(ref latest) == session.Snapshot.Version, TimeSpan.FromMinutes(1))).IsTrue();
    }

    /// <summary>Transactions, imports and scripts of the interface wait for each other instead of failing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritersTakeTurns()
    {
        using var directory = new TemporaryDirectory();
        await using var session = await OpenAsync(directory, "turns.dbrx", true);
        _ = await SessionReader.TextAsync(session, Setup);
        _ = await SessionReader.TextAsync(session, "CREATE TABLE n (i INTEGER); INSERT INTO n VALUES (0)");
        const string increment = "BEGIN; UPDATE n SET i = i + 1; COMMIT";
        await Task.WhenAll(
            Task.Run(() => InsertAsync(session, increment)),
            Task.Run(() => InsertAsync(session, "UPDATE n SET i = i + 1")),
            Task.Run(async () =>
            {
                for (var index = 0; index < Commits; index++)
                {
                    _ = await session.BatchAsync(increment, CancellationToken.None);
                    _ = await session.WriteAsync(static async (transaction, token) => _ = await transaction.ExecuteSqlAsync("UPDATE n SET i = i + 1", token), CancellationToken.None);
                }
            }));
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT i / {Commits} AS turns FROM n")).IsEqualTo("4");
    }

    /// <summary>A pinned state keeps old rows readable until it is released.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PinsStates()
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await SessionReader.TextAsync(session, Setup);
        using (var pin = session.Pins.Add("Before", session.Snapshot))
        {
            _ = await SessionReader.TextAsync(session, "DELETE FROM t");
            await Assert.That(session.Pins.Items[0].Name).IsEqualTo("Before");
            var rows = ResultSet.FromNamed(pin.Snapshot.QuerySql("SELECT name FROM t", CancellationToken.None), CancellationToken.None);
            await Assert.That(await SessionReader.TextAsync(rows.Rows)).IsEqualTo("x");
        }

        await Assert.That(session.Pins.Items).IsEmpty();
    }

    /// <summary>Opens or creates a database.</summary>
    /// <param name="directory">Its directory.</param>
    /// <param name="name">Its file name.</param>
    /// <param name="create">Whether it is new.</param>
    /// <returns>The session.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<NativeSession> OpenAsync(TemporaryDirectory directory, string name, bool create) =>
        SourceFactory.OpenDatabaseAsync(directory.File(name), new NativeOpenOptions { Create = create }, CancellationToken.None);

    /// <summary>Creates a closed database with one table.</summary>
    /// <param name="directory">Its directory.</param>
    /// <param name="name">Its file name.</param>
    /// <returns>Its path.</returns>
    private static async Task<string> CreateAsync(TemporaryDirectory directory, string name)
    {
        await using var session = await OpenAsync(directory, name, true);
        _ = await SessionReader.TextAsync(session, Setup);
        return session.Location;
    }

    /// <summary>Finds the schema of the attached database in the explorer.</summary>
    /// <param name="session">Session with the attachment.</param>
    /// <returns>The schema.</returns>
    private static async Task<CatalogItem> AttachedSchemaAsync(NativeSession session)
    {
        var databases = await SessionReader.ItemsAsync(session, null);
        var schemas = await SessionReader.ItemsAsync(session, databases[Alias]);
        return schemas["main"];
    }

    /// <summary>Repeats a script in its own editor.</summary>
    /// <param name="session">Open database.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Completion of every commit.</returns>
    private static async Task InsertAsync(NativeSession session, string sql)
    {
        await using var channel = session.OpenChannel();
        for (var index = 0; index < Commits; index++)
        {
            _ = await ScriptReader.RunAsync(channel, sql);
        }
    }

    /// <summary>Commits without the lock of the interface, as another part of a program could.</summary>
    /// <param name="session">Open database.</param>
    /// <returns>Completion of every commit.</returns>
    private static async Task InsertOutsideAsync(NativeSession session)
    {
        var options = new DatabaseWriteRetryOptions(Commits, TimeSpan.Zero, TimeSpan.FromMinutes(1));
        for (var index = 0; index < Commits; index++)
        {
            _ = await session.File!.WriteWithRetryAsync(
                static async (transaction, attempt, token) => _ = await transaction.ExecuteSqlAsync($"INSERT INTO t VALUES ({attempt.Number}, 'outside')", token),
                options,
                CancellationToken.None);
        }
    }
}
