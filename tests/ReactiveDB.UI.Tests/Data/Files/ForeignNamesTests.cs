// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Uses files whose names hold the characters that end a text or a name in SQL.</summary>
public sealed class ForeignNamesTests
{
    /// <summary>Name that would end the text of a statement and start another statement.</summary>
    private const string Name = "it's; DROP TABLE people; -- [1] {a} %41 #x";

    /// <summary>The same with characters that Windows does not allow.</summary>
    private const string UnixName = "it's \"quoted\"'); DROP TABLE people; -- <b> [1] {a} %41 #x?*|";

    /// <summary>Creates the only table.</summary>
    private const string People = "CREATE TABLE people (id INTEGER PRIMARY KEY, name VARCHAR(20)); INSERT INTO people VALUES (1, 'Ann'), (2, 'Bruno');";

    /// <summary>Counts the rows.</summary>
    private const string Count = "SELECT count(*) FROM people";

    /// <summary>Gets the name for this system.</summary>
    private static string Unusual => OperatingSystem.IsWindows() ? Name : UnixName;

    /// <summary>A data file and a table of several files are read under such a name.</summary>
    /// <param name="name">Name without an extension, or an empty text for the most unusual one of this system.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("sales {1}")]
    [Arguments("=1+1")]
    public async Task DataFilesAreRead(string name)
    {
        name = name.Length == 0 ? Unusual : name;
        using var directory = new TemporaryDirectory();
        var folder = Directory.CreateDirectory(directory.File("data")).FullName;
        var path = Path.Combine(folder, $"{name}.csv");
        await File.WriteAllTextAsync(path, "id\n1\n");
        await File.WriteAllTextAsync(Path.Combine(folder, "other.csv"), "id\n2\n");
        await using (var file = await SourceFactory.OpenPathAsync(path, CancellationToken.None))
        {
            var items = await SessionReader.ItemsAsync(file, null);
            await Assert.That(await SessionReader.TextAsync(file, file.SelectSql(items[$"{name}.csv"]))).IsEqualTo("1");
        }

        await using var session = await FileSession.OpenAsync(folder, CancellationToken.None);
        var listed = await SessionReader.ItemsAsync(session, null);
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(listed[$"{name}.csv"]))).IsEqualTo("1");
        var group = session.Add(await FileGroup.CreateAsync(name, [path, Path.Combine(folder, "other.csv")], new() { Folder = folder }, CancellationToken.None));
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(group))).IsEqualTo("1;2");
    }

    /// <summary>The files of a folder with such a name are read, one by one and together.</summary>
    /// <param name="isInside">Whether the folder is inside the opened one.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FoldersAreRead(bool isInside)
    {
        using var directory = new TemporaryDirectory();
        var folder = Directory.CreateDirectory(directory.File(Unusual)).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "first.csv"), "id\n1\n");
        await File.WriteAllTextAsync(Path.Combine(folder, "second.csv"), "id\n2\n");
        await using var session = await FileSession.OpenAsync(isInside ? directory.Path : folder, CancellationToken.None);
        var listed = await SessionReader.ItemsAsync(session, null);
        List<string> tables = [];
        var rows = 0;
        foreach (var (name, item) in listed)
        {
            var text = await SessionReader.TextAsync(session, session.SelectSql(item));
            rows += text.Split(';').Length;
            tables.Add($"{name}: {text}");
        }

        await Assert.That(tables).Contains(static text => text.EndsWith("first.csv: 1", StringComparison.Ordinal))
            .And.Contains(static text => text.EndsWith("second.csv: 2", StringComparison.Ordinal))
            .And.Contains(static text => text.Contains(": 1", StringComparison.Ordinal) && text.EndsWith('2'));

        // One table has the rows of both files.
        await Assert.That(rows).IsGreaterThan(tables.Count);
    }

    /// <summary>A ReactiveDB database is created, attached, backed up and exported under such a name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabasesAreUsed()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File($"{Unusual}.dbrx");
        var backup = directory.File($"{Unusual} 2.dbrx");
        var export = directory.File($"{Unusual}.json");
        await using (var session = (NativeSession)await SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None))
        {
            _ = await session.ExecuteAsync(People, CancellationToken.None);
            await NativeMaintenance.BackUpAsync(session.Store, backup, null, CancellationToken.None);
            var rows = new ExportFile(export, [token => TransferSource.FromRelationAsync(session, new(CatalogKind.Table, "people"), token)]);
            _ = await ExportRun.SaveAsync(ExportFormat.ForPath(export)!, ExportOptions.Default, [rows], false, new Progress<WorkProgress>(), CancellationToken.None);
            await Assert.That(await SessionReader.TextAsync(session, Count)).IsEqualTo("2");
        }

        await using var other = SourceFactory.CreateMemory(1);
        _ = await other.AttachAsync("first", path, true, CancellationToken.None);
        _ = await other.ExecuteAsync($"ATTACH {other.Dialect.Literal(backup)} AS second (READ_ONLY)", CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(other, "SELECT count(*) FROM first.main.people")).IsEqualTo("2");
        await Assert.That(await SessionReader.TextAsync(other, "SELECT count(*) FROM second.main.people")).IsEqualTo("2");
        await using var file = await SourceFactory.OpenPathAsync(export, CancellationToken.None);
        var items = await SessionReader.ItemsAsync(file, null);
        await Assert.That(await SessionReader.TextAsync(file, file.SelectSql(items[$"{Unusual}.json"]))).IsEqualTo("1|Ann;2|Bruno");
    }

    /// <summary>A SQLite database is opened and backed up under such a name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqliteDatabasesAreUsed()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File($"{Unusual}.db");
        var backup = directory.File($"{Unusual} 2.db");
        await using (var session = (ProviderSession)await SourceFactory.OpenSqliteAsync(path, true, CancellationToken.None))
        {
            _ = await session.ExecuteAsync(People, CancellationToken.None);
            _ = await SqliteReports.BackUpAsync(session, backup, true, new Progress<string>(), CancellationToken.None);
            await Assert.That(await SessionReader.TextAsync(session, Count)).IsEqualTo("2");
        }

        await using var copy = await SourceFactory.OpenSqliteAsync(backup, false, CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(copy, Count)).IsEqualTo("2");
    }
}
