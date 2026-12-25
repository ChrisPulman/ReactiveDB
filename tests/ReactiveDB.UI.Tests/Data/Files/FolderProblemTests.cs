// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Checks directories with links, hidden files, damaged files and names that look like patterns.</summary>
public sealed class FolderProblemTests
{
    /// <summary>Pattern for all text files.</summary>
    private const string Texts = "**/*.csv";

    /// <summary>Name of a text file.</summary>
    private const string First = "a.csv";

    /// <summary>Name of another text file.</summary>
    private const string Second = "b.csv";

    /// <summary>Contents of a file with one row.</summary>
    private const string One = "id\n1\n";

    /// <summary>Contents of a file with another row.</summary>
    private const string Two = "id\n2\n";

    /// <summary>Number of matching files.</summary>
    private const int Pair = 2;

    /// <summary>A link is left out, and the other files can still be read as one table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsDirectoriesWithLinks()
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, First, One);
        await WriteAsync(directory, "more/b.csv", Two);
        if (!TryLink(directory.File("link.csv"), directory.File(First)))
        {
            return;
        }

        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var items = await SessionReader.ItemsAsync(session, null);
        await Assert.That(string.Join(',', items.Keys)).IsEqualTo("a.csv,more/b.csv,**/*.csv");
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(items[Texts]))).IsEqualTo("1;2");
        var (files, isListed) = FileGroup.Find(Texts, directory.Path, CancellationToken.None);
        await Assert.That((files.Count, isListed)).IsEqualTo((Pair, true));
    }

    /// <summary>Files are read when the way to them passes through a link, as temporary directories do on some systems.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpensDirectoriesThroughLinks()
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, "real/a.csv", One);
        await LakeTables.WriteDeltaAsync(directory.File("real/orders"));
        if (!TryLink(directory.File("way"), directory.File("real")) || !TryLink(directory.File("late.csv"), directory.File("way/a.csv")))
        {
            return;
        }

        await using var session = await FileSession.OpenAsync(directory.File("way"), CancellationToken.None);
        await Assert.That(session.Name).IsEqualTo("way");
        foreach (var (name, expected) in ((string Name, string Expected)[])[(First, "1"), ("orders", "2|s")])
        {
            await Assert.That(await SessionReader.TextAsync(session, session.SelectSql((await SessionReader.ItemsAsync(session, null))[name]))).IsEqualTo(expected);
        }

        foreach (var path in (string[])["way/a.csv", "late.csv"])
        {
            await using var single = await FileSession.OpenAsync(directory.File(path), CancellationToken.None);
            await Assert.That(await SessionReader.TextAsync(single, single.SelectSql((await SessionReader.ItemsAsync(single, null)).GetAt(0).Value))).IsEqualTo("1");
        }
    }

    /// <summary>Hidden files are not listed, so a table of all files does not read them either.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeavesOutHiddenFiles()
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, First, One);
        await WriteAsync(directory, Second, Two);
        await WriteAsync(directory, ".old/c.csv", "id\n3\n");
        await WriteAsync(directory, "more/d.csv", "id\n4\n");
        if (OperatingSystem.IsWindows())
        {
            File.SetAttributes(directory.File(".old"), FileAttributes.Hidden | FileAttributes.Directory);
        }

        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var group = (await SessionReader.ItemsAsync(session, null))[Texts];
        await Assert.That(group.Detail).IsEqualTo("CSV · 3 files as one table");
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(group))).IsEqualTo("1;2;4");
    }

    /// <summary>One damaged compressed file does not keep the directory from opening.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpensDirectoriesWithDamagedFiles()
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, "a.csv.gz", "this is not compressed");
        await using (var stream = new GZipStream(File.Create(directory.File("b.csv.gz")), CompressionLevel.Fastest))
        {
            await stream.WriteAsync("id\n1\n"u8.ToArray());
        }

        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var items = await SessionReader.ItemsAsync(session, null);
        await Assert.That(items["a.csv.gz"].Detail).IsEqualTo("CSV · cannot be read");
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(items["b.csv.gz"]))).IsEqualTo("1");
    }

    /// <summary>One line that does not fit hides neither the columns of a file nor the reason why its rows cannot be read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsColumnsOfFilesWithBadLines()
    {
        const string text = "id,name\n1,Ann\n2,Bo,extra\n";
        const string damaged = "broken.csv.gz";
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, First, text);
        await File.WriteAllTextAsync(directory.File(Second), text, System.Text.Encoding.Unicode);
        await WriteAsync(directory, damaged, "this is not compressed");
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var tables = new Dictionary<string, TableModel>(StringComparer.Ordinal);
        foreach (var table in (await SourceNames.Of(session).ReadAsync()).Tables)
        {
            tables.Add(table.Item.Name, table);
        }

        foreach (var name in (string[])[First, Second])
        {
            await Assert.That(string.Join(',', new List<ColumnModel>(tables[name].Columns).ConvertAll(static column => column.Name))).IsEqualTo("id,name");
            await Assert.That(async () => await SessionReader.TextAsync(session, session.SelectSql(tables[name].Item))).Throws<Exception>().WithMessageContaining("CSV width differs");
        }

        await Assert.That(() => QuestionSql.Write(GuideSource.Of(session)!, new([new(damaged, damaged)]), tables))
            .Throws<ArgumentException>().WithMessageContaining("is damaged");
    }

    /// <summary>Names with characters of patterns stand for exactly one file.</summary>
    /// <param name="name">File name.</param>
    /// <param name="other">Another file that the name would match as a pattern.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("data[1].csv", "data1.csv")]
    [Arguments("what?.csv", "whats.csv")]
    [Arguments("a*.csv", "ab.csv")]
    public async Task ReadsFilesWhoseNamesLookLikePatterns(string name, string other)
    {
        if (OperatingSystem.IsWindows() && !name.Contains('['))
        {
            return;
        }

        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, name, One);
        await WriteAsync(directory, other, Two);
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var items = await SessionReader.ItemsAsync(session, null);
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(items[name]))).IsEqualTo("1");
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(*) FROM {session.Source(items["*.csv"])}")).IsEqualTo("2");

        List<string> files = [directory.File(name), directory.File(other)];
        var group = session.Add(await FileGroup.CreateAsync("both", files, new() { Folder = directory.Path }, CancellationToken.None));
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(group))).IsEqualTo("1;2");
        await Assert.That(FileGroup.Find(name, directory.Path, CancellationToken.None).Files).Contains(directory.File(name));
    }

    /// <summary>A Parquet file with such a name keeps the direct reader and its row count.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsParquetWhoseNameLooksLikeAPattern()
    {
        const string name = "part[1].parquet";
        using var directory = new TemporaryDirectory();
        await SampleFiles.WriteParquetAsync(directory.File(name));
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var item = (await SessionReader.ItemsAsync(session, null))[name];
        await Assert.That(item.Rows).IsEqualTo(SampleFiles.Rows);
        await Assert.That(FileCall.Find(session.SelectSql(item))[0].IsSingle).IsTrue();
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(*) FROM {session.Source(item)}")).IsEqualTo("5");
    }

    /// <summary>Entries that are added or removed while the files are read again keep the last word.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsEntriesAddedDuringRefresh()
    {
        const int groups = 40;
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, First, One);
        await WriteAsync(directory, Second, Two);
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var options = new GroupOptions { Folder = directory.Path, Pattern = "*.csv" };
        List<string> files = [directory.File(First), directory.File(Second)];
        var removed = new List<CatalogItem>();
        for (var index = 0; index < groups; index++)
        {
            removed.Add(session.Add(await FileGroup.CreateAsync($"old_{index}", files, options, CancellationToken.None)));
        }

        await WriteAsync(directory, "c.csv", "id\n3\n");
        var added = new List<string>();
        var relation = await FileGroup.CreateAsync("new", files, options, CancellationToken.None);
        var refresh = Task.Run(() => session.RefreshAsync(CancellationToken.None));
        using var pause = new PeriodicTimer(TimeSpan.FromMilliseconds(1));
        do
        {
            added.Add(session.Add(relation).Name);
            if (added.Count <= groups)
            {
                session.Remove(removed[added.Count - 1]);
            }
        }
        while (!refresh.IsCompleted && await pause.WaitForNextTickAsync());

        await Assert.That((await refresh).Added).IsEqualTo(1);
        var items = await SessionReader.ItemsAsync(session, null);
        await Assert.That(added.FindAll(name => !items.ContainsKey(name))).IsEmpty();
        await Assert.That(removed.FindAll(item => items.ContainsKey(item.Name)).Count).IsEqualTo(Math.Max(0, groups - added.Count));
    }

    /// <summary>Creates a link when the system allows it.</summary>
    /// <param name="path">New link.</param>
    /// <param name="target">Existing file or directory.</param>
    /// <returns>Whether the link was created.</returns>
    private static bool TryLink(string path, string target)
    {
        try
        {
            _ = Directory.Exists(target) ? Directory.CreateSymbolicLink(path, target) : File.CreateSymbolicLink(path, target);
            return true;
        }
        catch (IOException)
        {
            // Windows only lets administrators and developers create links.
            return false;
        }
    }

    /// <summary>Writes a text file and its directory.</summary>
    /// <param name="directory">Test directory.</param>
    /// <param name="name">Relative path.</param>
    /// <param name="text">Contents.</param>
    /// <returns>Completion of the write.</returns>
    private static async Task WriteAsync(TemporaryDirectory directory, string name, string text)
    {
        var path = directory.File(name);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, text);
    }
}
