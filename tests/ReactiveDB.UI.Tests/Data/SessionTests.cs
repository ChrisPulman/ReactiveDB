// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks database sessions through the operations used by the interface.</summary>
public sealed class SessionTests
{
    /// <summary>Script creating a small table.</summary>
    private const string Setup =
        "CREATE TABLE items(id INTEGER, name VARCHAR(20)); INSERT INTO items VALUES (1, 'one'), (2, NULL);";

    /// <summary>Rows of the table as compact text.</summary>
    private const string Rows = "1|one;2|NULL";

    /// <summary>Table created by the script.</summary>
    private const string Table = "items";

    /// <summary>Rows imported by the type check, which need several statements.</summary>
    private const int ImportRows = 1500;

    /// <summary>A new file exists at once, keeps its data and appears in the explorer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CreatesAndReopensDatabase()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("sample.dbrx");
        await using (var session = await SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None))
        {
            await Assert.That(File.Exists(path)).IsTrue();
            await Assert.That(await SessionReader.TextAsync(session, Setup)).IsEqualTo("affected 2");
            await Assert.That(await SessionReader.TextAsync(session, "SELECT name FROM items ORDER BY id; SELECT count(*) AS n FROM items;")).IsEqualTo("2");
            await Assert.That(await SessionReader.TextAsync(session, "INSERT INTO items VALUES (3, 'three') RETURNING id")).IsEqualTo("3");
            await Assert.That(await SessionReader.TextAsync(session, "BEGIN; DELETE FROM items WHERE id = 3; COMMIT;")).StartsWith("affected");
        }

        await Assert.That(() => SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None)).Throws<IOException>();
        await using var reopened = await SourceFactory.OpenPathAsync(path, CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(reopened, "SELECT * FROM items ORDER BY id")).IsEqualTo(Rows);
        await Assert.That(await SessionReader.TextAsync(reopened, "CREATE VIEW named AS SELECT name FROM items")).StartsWith("affected");
        var schema = (await SessionReader.ItemsAsync(reopened, null))["main"];
        var relations = await SessionReader.ItemsAsync(reopened, schema);
        await Assert.That(relations[Table].Kind).IsEqualTo(CatalogKind.Table);
        await Assert.That(relations["named"].Kind).IsEqualTo(CatalogKind.View);
        var table = relations[Table];
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(reopened, table)).Keys)).IsEqualTo("id,name");
        await Assert.That(await SessionReader.TextAsync(reopened, reopened.SelectSql(table))).IsEqualTo(Rows);
    }

    /// <summary>Missing databases are reported instead of being created.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingDatabaseIsNotCreated()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("missing.dbrx");
        await Assert.That(() => SourceFactory.OpenPathAsync(path, CancellationToken.None)).Throws<FileNotFoundException>();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>A file with the extension of SQLite that is something else is named as such, not as a data file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OtherFileIsNoDatabase()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("letter.sqlite");
        await File.WriteAllTextAsync(path, "Dear Ana, this is only a letter with more than sixteen letters.");
        var error = await Assert.That(() => SourceFactory.OpenPathAsync(path, CancellationToken.None)).Throws<Exception>();
        await Assert.That(ErrorText.For(error!)).Contains("not a SQLite database");
    }

    /// <summary>Commits from the session are published to live queries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PublishesChanges()
    {
        await using var session = SourceFactory.CreateMemory(1);
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = session.Changes!.Subscribe(new ActionObserver(version =>
        {
            if (version > 0)
            {
                _ = changed.TrySetResult();
            }
        }));
        _ = await SessionReader.TextAsync(session, Setup);
        await changed.Task.WaitAsync(TimeSpan.FromMinutes(1));
        await Assert.That(changed.Task.IsCompletedSuccessfully).IsTrue();
    }

    /// <summary>Opening a database reports no change, so that live results do not run twice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReportsOnlyChanges()
    {
        await using var session = SourceFactory.CreateMemory(1);
        var reported = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var subscription = session.Changes!.Subscribe(new ActionObserver(version => _ = reported.TrySetResult(version)));
        await Task.Delay(TimeSpan.FromSeconds(1));
        await Assert.That(reported.Task.IsCompleted).IsFalse();
        _ = await SessionReader.TextAsync(session, Setup);
        await Assert.That(await reported.Task.WaitAsync(TimeSpan.FromMinutes(1))).IsGreaterThan(0);
    }

    /// <summary>SQLite databases are created, browsed, changed and read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UsesSqlite()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("sample.db");
        await using (var session = await SourceFactory.OpenSqliteAsync(path, true, CancellationToken.None))
        {
            await Assert.That(File.Exists(path)).IsTrue();
            _ = await SessionReader.TextAsync(session, Setup);
            _ = await SessionReader.TextAsync(session, "CREATE VIEW v AS SELECT 1 AS one");
        }

        await using var reopened = await SourceFactory.OpenPathAsync(path, CancellationToken.None);
        await Assert.That(reopened.Adapter).IsEqualTo("SQLite");
        await Assert.That(await SessionReader.TextAsync(reopened, "SELECT * FROM items ORDER BY id")).IsEqualTo(Rows);
        var relations = await SessionReader.ItemsAsync(reopened, null);
        await Assert.That(relations["v"].Kind).IsEqualTo(CatalogKind.View);
        var table = relations[Table];
        await Assert.That((await SessionReader.ItemsAsync(reopened, table)).Keys).Contains("name");
        await Assert.That(await SessionReader.TextAsync(reopened, reopened.SelectSql(table))).IsEqualTo(Rows);
    }

    /// <summary>Imports keep every portable type in ReactiveDB and SQLite.</summary>
    /// <param name="sqlite">Whether SQLite is the destination.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ImportsTypedRows(bool sqlite)
    {
        using var directory = new TemporaryDirectory();
        await using var session = sqlite
            ? await SourceFactory.OpenSqliteAsync(directory.File("target.db"), true, CancellationToken.None)
            : SourceFactory.CreateMemory(1);
        const string names = "number,big,real,exact,flag,text,data,id,day,time,stamp,instant";
        var stamp = DateTime.UnixEpoch.AddMilliseconds(1);
        object?[] row =
        [
            1, 1L << 40, double.Epsilon, decimal.One, true, "it's", "AB"u8.ToArray(), Guid.Empty, DateOnly.FromDateTime(stamp), TimeOnly.FromDateTime(stamp),
            stamp, new DateTimeOffset(stamp),
        ];
        object?[][] rows = [.. Enumerable.Repeat(row, ImportRows), new object?[row.Length]];
        var shape = await RowShape.InferAsync(SessionReader.Rows(names, rows), CancellationToken.None);
        await Assert.That(await session.ImportAsync("copied", shape, new Progress<long>(), CancellationToken.None)).IsEqualTo(rows.Length);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*) AS n, count(data) AS d FROM copied")).IsEqualTo("1501|1500");
        await Assert.That(await SessionReader.TextAsync(session, "SELECT number, big, real, text, data FROM copied LIMIT 1")).IsEqualTo("1|1099511627776|5E-324|it's|0x4142");
    }

    /// <summary>A failed import leaves no table behind.</summary>
    /// <param name="sqlite">Whether SQLite is the destination.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FailedImportRemovesTable(bool sqlite)
    {
        using var directory = new TemporaryDirectory();
        await using var session = sqlite
            ? await SourceFactory.OpenSqliteAsync(directory.File("target.db"), true, CancellationToken.None)
            : SourceFactory.CreateMemory(1);
        object?[][] rows = [.. Enumerable.Repeat<object?[]>([1], RowShape.SampleRows), ["late"]];
        var shape = await RowShape.InferAsync(SessionReader.Rows("n", rows), CancellationToken.None);
        await Assert.That(async () => await session.ImportAsync("copied", shape, new Progress<long>(), CancellationToken.None)).Throws<FormatException>();
        _ = await SessionReader.TextAsync(session, "CREATE TABLE copied(n INTEGER)");
        await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*) AS n FROM copied")).IsEqualTo("0");
    }

    /// <summary>Passwords are removed before settings are stored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemovesSecrets()
    {
        var secret = System.Security.Cryptography.RandomNumberGenerator.GetHexString(sizeof(long));
        var server = new ServerDetails("db.example", 1, "sales", "reader", secret, string.Empty);
        foreach (var dialect in ProviderDialect.Servers)
        {
            var text = dialect.Build(server);
            await Assert.That(text).Contains(secret);
            await Assert.That(ProviderText.WithoutSecrets(text)).DoesNotContain(secret);
        }

        foreach (var name in (string[])["PSW", "pwd", "Password", "SSL Password", "Passfile", "CertificatePassword", "Access Token"])
        {
            await Assert.That(ProviderText.WithoutSecrets($"{name}={secret}")).DoesNotContain(secret);
        }

        await Assert.That(server.Location).DoesNotContain(secret);
    }
}
