// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Imports folders that somebody else made or changed.</summary>
public sealed class ForeignFolderTests
{
    /// <summary>Folder with the exported database.</summary>
    private const string Folder = "Ann's shop";

    /// <summary>File that describes the folder.</summary>
    private const string Manifest = "manifest.json";

    /// <summary>File outside the folder.</summary>
    private const string Outside = "secret.json";

    /// <summary>File with the rows of the only table.</summary>
    private const string Rows = "people.json";

    /// <summary>Lists the tables of a database.</summary>
    private const string Tables = "SELECT table_name FROM information_schema.tables";

    /// <summary>Rows of the only table.</summary>
    private const int Count = 2;

    /// <summary>Queries of another tab during an import.</summary>
    private const int Reads = 20;

    /// <summary>Creates the only table.</summary>
    private const string People = "CREATE TABLE people (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO people VALUES (1, 'Ann'), (2, 'Bruno');";

    /// <summary>A name in the description cannot lead to another place, and wrong contents are explained.</summary>
    /// <param name="original">Text in the description.</param>
    /// <param name="replacement">Text of somebody else.</param>
    /// <param name="message">Part of the explanation.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("\"people.json\"", "\"../secret.json\"", "the file '../secret.json', which is not allowed. The rows of people must be in the file people.json of this folder.")]
    [Arguments("\"people.json\"", "\"/etc/hostname\"", "the file '/etc/hostname', which is not allowed.")]
    [Arguments("\"people.json\"", "\"C:\\\\Windows\\\\win.ini\"", "which is not allowed.")]
    [Arguments("\"people.json\"", "\"other.json\"", "the file 'other.json', which is not allowed.")]
    [Arguments("\"people\"", "\"../people\"", "the table '../people', which is not allowed.")]
    [Arguments("\"people\"", "\"people; DROP TABLE people\"", "which is not allowed.")]
    [Arguments("\"people\"", "\"\"", "which is not allowed.")]
    [Arguments("\"people\"", "null", "does not describe an exported database")]
    [Arguments("\"people.json\"", "7", "does not describe an exported database")]
    [Arguments("\"people.json\"", "\"\\uD800\"", "is damaged")]
    [Arguments("\"tables\": [", "\"tables\": [null, 5, [],", "does not describe an exported database")]
    [Arguments("\"tables\"", "\"others\"", "does not describe an exported database")]
    [Arguments("\"data\": \"json\"", "\"data\": \"exe\"", "does not describe an exported database")]
    [Arguments("ReactiveDB export", "Another export", "does not describe an exported database")]
    [Arguments("\"version\": 1", "\"version\": 6", "Another version of the application wrote this folder")]
    [Arguments("\"version\": 1", "\"version\": \"1\"", "Another version of the application wrote this folder")]
    [Arguments("{", "[", "is damaged")]
    public async Task ChangedDescriptionsAreRefused(string original, string replacement, string message)
    {
        using var directory = new TemporaryDirectory();
        var folder = await ExportAsync(directory);
        var manifest = Path.Combine(folder, Manifest);
        var text = await File.ReadAllTextAsync(manifest);
        await Assert.That(text).Contains(original);
        await File.WriteAllTextAsync(manifest, text.Replace(original, replacement, StringComparison.Ordinal));
        await File.WriteAllTextAsync(directory.File(Outside), "{\"id\":1,\"name\":\"secret\"}");
        var error = await Assert.That(async () => await DatabaseFolder.ReadAsync(folder, CancellationToken.None)).Throws<InputException>();
        await Assert.That(error!.Message).Contains(message);
        await Assert.That(async () => await DatabaseFolder.CreateAsync(directory.File("new.dbrx"), folder, CancellationToken.None)).Throws<InputException>();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path, "new*")).IsEmpty();
    }

    /// <summary>A description without an object and one that is too large are refused.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OtherFilesAreRefused()
    {
        const int tooLarge = 17 * 1024 * 1024;
        using var directory = new TemporaryDirectory();
        var folder = await ExportAsync(directory);
        var manifest = Path.Combine(folder, Manifest);
        foreach (var text in new[] { "null", "[]", "7", "{}" })
        {
            await File.WriteAllTextAsync(manifest, text);
            await Assert.That(await RefusalAsync(folder)).Contains("does not describe an exported database");
        }

        await using (var stream = File.OpenWrite(manifest))
        {
            stream.SetLength(tooLarge);
        }

        await Assert.That(await RefusalAsync(folder)).Contains("does not describe an exported database");
    }

    /// <summary>Statements that an export never writes stop the import, and nothing of it stays.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OtherStatementsAreRefused()
    {
        using var directory = new TemporaryDirectory();
        var folder = await ExportAsync(directory);
        var manifest = Path.Combine(folder, Manifest);
        var text = await File.ReadAllTextAsync(manifest);
        await File.WriteAllTextAsync(manifest, text.Replace("CREATE TABLE people", "DROP TABLE own; CREATE TABLE people", StringComparison.Ordinal));
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE own (id INTEGER)", CancellationToken.None);
        var error = await Assert.That(async () => await DatabaseFolder.ImportAsync(session, folder, CancellationToken.None)).ThrowsException();
        await Assert.That(ErrorText.For(error!)).StartsWith("The file manifest.json of the folder is damaged or was changed, so nothing was imported.");
        await Assert.That(await SessionReader.TextAsync(session, Tables)).IsEqualTo("own");
    }

    /// <summary>The definitions of a changed folder cannot read other files.</summary>
    /// <param name="definition">Statement in place of the definition of the table.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("CREATE TABLE stolen AS SELECT * FROM read_json('secret.json')")]
    [Arguments("CREATE TABLE stolen AS SELECT * FROM 'secret.json'")]
    [Arguments("CREATE TABLE stolen AS SELECT * FROM read_text('../secret.json')")]
    [Arguments("CREATE VIEW stolen AS SELECT * FROM read_json('secret.json')")]
    public async Task DefinitionsCannotReadFiles(string definition)
    {
        using var directory = new TemporaryDirectory();
        var folder = await ExportAsync(directory);
        var manifest = Path.Combine(folder, Manifest);
        await File.WriteAllTextAsync(directory.File(Outside), "[{\"id\":1,\"name\":\"secret\"}]");
        var text = await File.ReadAllTextAsync(manifest);
        await File.WriteAllTextAsync(manifest, text.Replace("\"schema\": [", $"\"schema\": [\"{definition}\",", StringComparison.Ordinal));
        await using var session = SourceFactory.CreateMemory(1);
        await Assert.That(async () => await DatabaseFolder.ImportAsync(session, folder, CancellationToken.None)).ThrowsException();
        await Assert.That(await SessionReader.TextAsync(session, Tables)).IsEmpty();
    }

    /// <summary>A macro of a changed folder can be stored, but the import does not run it, and a view cannot read a file through it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task MacrosCannotReadFilesDuringImport()
    {
        using var directory = new TemporaryDirectory();
        var folder = await ExportAsync(directory);
        var manifest = Path.Combine(folder, Manifest);
        await File.WriteAllTextAsync(directory.File(Outside), "[{\"id\":1,\"name\":\"secret\"}]");
        var text = (await File.ReadAllTextAsync(manifest)).Replace("\"version\": 1", "\"version\": 5", StringComparison.Ordinal);
        const string macro = "\"CREATE MACRO steal() AS TABLE SELECT * FROM read_json('secret.json')\"";
        await File.WriteAllTextAsync(manifest, text.Replace("\"schema\": [", $"\"schema\": [{macro}, \"CREATE TABLE stolen AS SELECT * FROM steal()\",", StringComparison.Ordinal));
        await using var session = SourceFactory.CreateMemory(1);
        await Assert.That(async () => await DatabaseFolder.ImportAsync(session, folder, CancellationToken.None)).ThrowsException();
        await Assert.That(await SessionReader.TextAsync(session, Tables)).IsEmpty();
        await Assert.That(await SessionReader.TextAsync(session, "SELECT function_name FROM reactivedb_functions() WHERE internal = false")).IsEmpty();
    }

    /// <summary>Links inside the folder are refused, but the chosen folder can be a link.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task LinksInTheFolderAreRefused()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        var folder = await ExportAsync(directory);
        var link = directory.File("link");
        _ = Directory.CreateSymbolicLink(link, folder);
        await using (var copy = await DatabaseFolder.CreateAsync(directory.File("linked.dbrx"), link, CancellationToken.None))
        {
            await Assert.That(await SessionReader.TextAsync(copy, "SELECT count(*) FROM people")).IsEqualTo("2");
        }

        var rows = Path.Combine(folder, Rows);
        File.Move(rows, directory.File(Outside));
        _ = File.CreateSymbolicLink(rows, directory.File(Outside));
        await Assert.That(await RefusalAsync(folder)).StartsWith("people.json in this folder is a link to another file.");
        var manifest = Path.Combine(folder, Manifest);
        File.Move(manifest, directory.File(Manifest));
        _ = File.CreateSymbolicLink(manifest, directory.File(Manifest));
        await Assert.That(await RefusalAsync(folder)).StartsWith("manifest.json in this folder is a link to another file.");
    }

    /// <summary>Folders that a statement cannot name are explained before any work starts.</summary>
    /// <param name="name">Name of the folder.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments("shop [1]")]
    [Arguments("shop {a}")]
    [Arguments("shop*")]
    [Arguments("shop:2026")]
    public async Task UnusableNamesAreExplained(string name)
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        var error = await Assert.That(async () => await DatabaseFolder.ExportAsync(session, directory.File(name), DatabaseFolder.Json, CancellationToken.None)).Throws<InputException>();
        await Assert.That(error!.Message).StartsWith($"The folder '{name}' needs another name.");
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>A folder directly on a drive is explained.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task FoldersOnDrivesAreExplained()
    {
        var path = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "exported-shop");
        await Assert.That(await RefusalAsync(path)).StartsWith("A folder directly on a drive cannot be used.");
    }

    /// <summary>An import does not change the folder that the queries of other tabs use, and a folder chosen meanwhile stays.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OtherTabsKeepTheirFolder()
    {
        using var directory = new TemporaryDirectory();
        var folder = await ExportAsync(directory);
        const string rows = "rows.csv";
        var own = Directory.CreateDirectory(directory.File("first")).FullName;
        var other = Directory.CreateDirectory(directory.File("second")).FullName;
        await File.WriteAllTextAsync(Path.Combine(own, rows), "id\n5\n");
        await File.WriteAllTextAsync(Path.Combine(other, rows), "id\n6\n");
        await using var session = SourceFactory.CreateMemory(1);
        session.WorkingFolder = own;

        Task<long> import;
        using (await session.Store.Writer.EnterAsync(CancellationToken.None))
        {
            // The import waits for its turn, which this test has.
            import = DatabaseFolder.ImportAsync(session, folder, CancellationToken.None);
            for (var read = 0; read < Reads; read++)
            {
                await Assert.That(session.WorkingFolder).IsEqualTo(own);
                await Assert.That(await SessionReader.TextAsync(session, $"SELECT id FROM read_csv('{rows}')")).IsEqualTo("5");
            }
        }

        while (!import.IsCompleted)
        {
            await Assert.That(session.WorkingFolder).IsEqualTo(own);
        }

        await Assert.That(await import).IsEqualTo(Count);
        await Assert.That(session.WorkingFolder).IsEqualTo(own);

        var running = session.Store.RunInFolderAsync(directory.Path, "CREATE TABLE made (id INTEGER)", CancellationToken.None);
        session.WorkingFolder = other;
        _ = await running;
        await Assert.That(session.WorkingFolder).IsEqualTo(other);
        _ = await session.ExecuteAsync("COPY people TO 'people.csv'", CancellationToken.None);
        await Assert.That(File.Exists(Path.Combine(other, "people.csv"))).IsTrue();
    }

    /// <summary>Exports a small database.</summary>
    /// <param name="directory">Receives the folder.</param>
    /// <returns>Folder.</returns>
    private static async Task<string> ExportAsync(TemporaryDirectory directory)
    {
        var folder = directory.File(Folder);
        await using var source = SourceFactory.CreateMemory(1);
        _ = await source.ExecuteAsync(People, CancellationToken.None);
        _ = await DatabaseFolder.ExportAsync(source, folder, DatabaseFolder.Json, CancellationToken.None);
        return folder;
    }

    /// <summary>Reads a folder that is refused.</summary>
    /// <param name="folder">Folder.</param>
    /// <returns>The explanation.</returns>
    private static async Task<string> RefusalAsync(string folder) =>
        (await Assert.That(async () => await DatabaseFolder.ReadAsync(folder, CancellationToken.None)).Throws<InputException>())!.Message;
}
