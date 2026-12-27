// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Sources;

namespace ReactiveDB.UI.Tests.State.Sources;

/// <summary>Checks what is remembered about files and connections.</summary>
public sealed class SourceMemoryTests
{
    /// <summary>File beside the preferences.</summary>
    private const string FileName = "sources.json";

    /// <summary>First database.</summary>
    private const string First = "/a.dbrx";

    /// <summary>Second database.</summary>
    private const string Second = "/b.dbrx";

    /// <summary>Names of both connections.</summary>
    private const string Both = "Home,Work";

    /// <summary>Folder for the files of queries.</summary>
    private const string Folder = "/data";

    /// <summary>Kind of the first server.</summary>
    private const string PostgreSql = "PostgreSQL";

    /// <summary>Host of the first server.</summary>
    private const string PostgreSqlHost = "db.example";

    /// <summary>Kind of the second server.</summary>
    private const string MySql = "MySQL";

    /// <summary>Host of the second server.</summary>
    private const string MySqlHost = "localhost";

    /// <summary>Usual port of PostgreSQL.</summary>
    private const int PostgreSqlPort = 5432;

    /// <summary>Usual port of MySQL.</summary>
    private const int MySqlPort = 3306;

    /// <summary>Entries without a needed value are left out, and the others stay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncompleteEntriesAreLeftOut()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File(FileName), """
            {
              "Files": [null, {}, {"Path":"/a.dbrx","Attachments":[null, {"Alias":"x"}, {"Alias":"shop","Path":"/shop.dbrx"}]}],
              "Connections": [null, {"Name":"Broken"}, {"Name":"Wrong","Adapter":"MySQL","Host":"localhost","User":null}, {"Name":"Work","Adapter":"PostgreSQL","Host":"db.example","Port":5432}]
            }
            """);
        var memory = new SourceMemory(directory.Path);
        await Assert.That(Names(memory)).IsEqualTo("Work");
        await Assert.That(memory.FindConnection("broken")).IsNull();
        await Assert.That(memory.Find(First).Attachments!).HasSingleItem();
        await Assert.That(memory.Find(Second).IsEmpty).IsTrue();
    }

    /// <summary>Facts and connections return after a restart, and empty facts are removed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemembersFacts()
    {
        using var directory = new TemporaryDirectory();
        var memory = new SourceMemory(directory.Path);
        memory.Update(First, static record => record with { Keys = new Dictionary<string, string?> { ["orders"] = "Id", ["logs"] = null } });
        memory.Update(Second, static record => record with { Attachments = [new("shop", "/shop.dbrx", true)] });
        memory.SaveConnection(new("Work", PostgreSql, PostgreSqlHost, PostgreSqlPort, "sales", "ann"), null);
        memory.SaveConnection(new("Home", MySql, MySqlHost, MySqlPort), null);
        await memory.FlushAsync();
        var again = new SourceMemory(directory.Path);
        await Assert.That(again.Find(First).Keys!["orders"]).IsEqualTo("Id");
        await Assert.That(again.Find(First).Keys!.ContainsKey("logs")).IsTrue();
        await Assert.That(again.Find(Second).Attachments![0]).IsEqualTo(new("shop", "/shop.dbrx", true));
        await Assert.That(Names(again)).IsEqualTo(Both);
        again.SaveConnection(again.FindConnection("work")! with { Name = "Office" }, "Work");
        again.RemoveConnection("home");
        again.Update(Second, static record => record with { Attachments = null });
        await again.FlushAsync();
        var last = await File.ReadAllTextAsync(directory.File(FileName));
        await Assert.That(last).DoesNotContain(Second);
        await Assert.That(Names(new(directory.Path))).IsEqualTo("Office");
    }

    /// <summary>Two windows that are open at the same time keep what the other one saves.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WindowsShareTheFile()
    {
        using var directory = new TemporaryDirectory();
        var first = new SourceMemory(directory.Path);
        var second = new SourceMemory(directory.Path);
        first.SaveConnection(new("Work", PostgreSql, PostgreSqlHost, PostgreSqlPort), null);
        first.Update(First, static record => record with { WorkingFolder = Folder });
        await first.FlushAsync();
        var path = directory.File(FileName);
        var firstWrite = File.GetLastWriteTimeUtc(path);
        second.SaveConnection(new("Home", MySql, MySqlHost, MySqlPort), null);
        second.Update(Second, static record => record with { WorkingFolder = Folder });
        await second.FlushAsync();
        File.SetLastWriteTimeUtc(path, firstWrite);
        var last = new SourceMemory(directory.Path);
        await Assert.That(Names(last)).IsEqualTo(Both);
        await Assert.That(last.Find(First).WorkingFolder).IsEqualTo(Folder);
        await Assert.That(last.Find(Second).WorkingFolder).IsEqualTo(Folder);
        first.Refresh();
        await Assert.That(Names(first)).IsEqualTo(Both);
    }

    /// <summary>A file that cannot be opened at the moment is not replaced.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LockedFileKeepsItsConnections()
    {
        using var directory = new TemporaryDirectory();
        var first = new SourceMemory(directory.Path);
        first.SaveConnection(new("Work", PostgreSql, PostgreSqlHost, PostgreSqlPort), null);
        await first.FlushAsync();
        await using (new FileStream(directory.File(FileName), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var second = new SourceMemory(directory.Path);
            second.SaveConnection(new("Home", MySql, MySqlHost, MySqlPort), null);
            await second.FlushAsync();
        }

        await Assert.That(Names(new(directory.Path))).IsEqualTo("Work");
    }

    /// <summary>An unreadable file is kept under another name instead of being overwritten.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsUnreadableFile()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File(FileName), "{ damaged");
        var memory = new SourceMemory(directory.Path);
        await Assert.That(memory.Connections).IsEmpty();
        await Assert.That(await File.ReadAllTextAsync(directory.File($"{FileName}.unreadable"))).IsEqualTo("{ damaged");
    }

    /// <summary>Joins the names of the saved connections.</summary>
    /// <param name="memory">Saved connections.</param>
    /// <returns>Names in order.</returns>
    private static string Names(SourceMemory memory)
    {
        var names = new List<string>();
        foreach (var connection in memory.Connections)
        {
            names.Add(connection.Name);
        }

        return string.Join(',', names);
    }
}
