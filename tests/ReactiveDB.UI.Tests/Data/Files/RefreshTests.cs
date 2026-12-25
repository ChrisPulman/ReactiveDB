// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Checks that new, changed and removed files are found, and that groups of files become tables.</summary>
public sealed class RefreshTests
{
    /// <summary>Name of a file.</summary>
    private const string First = "a.csv";

    /// <summary>Listing a directory again finds new, changed and removed files and keeps the options of the others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FindsChanges()
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, First, "x\n1\n");
        await WriteAsync(directory, "b.csv", "x\n2\n");
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var item = (await SessionReader.ItemsAsync(session, null))[First];
        session.SetTextOptions(item, session.TextOptions(item)! with { HasHeader = false });
        await Assert.That((await session.RefreshAsync(CancellationToken.None)).IsEmpty).IsTrue();

        File.Delete(directory.File("b.csv"));
        await WriteAsync(directory, "c/new.csv", "y\n3\n");
        var changes = await session.RefreshAsync(CancellationToken.None);
        await Assert.That(changes.Text).IsEqualTo("1 new file, 1 removed file.");
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(session, null)).Keys)).IsEqualTo("a.csv,c/new.csv,**/*.csv");
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(item))).IsEqualTo("x;1");

        // The columns are found again after a file has changed.
        await Assert.That((await SessionReader.ItemsAsync(session, item)).Count).IsEqualTo(1);
        await WriteAsync(directory, First, "x,y,z\n1,2,3\n");
        await Assert.That((await SessionReader.ItemsAsync(session, null)).ContainsKey(First)).IsTrue();
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(session, item)).Keys)).IsEqualTo("column0,column1,column2");
    }

    /// <summary>Chosen files and patterns become tables that tell where a row comes from, and follow new files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QueriesFilesAsOneTable()
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, "d/month=1/a.csv", "x\n1\n");
        await WriteAsync(directory, "d/month=2/b.csv", "x,y\n2,b\n");
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var options = new GroupOptions { Folder = directory.Path, Pattern = "d/**/*.csv", HasPartitions = true, HasFileColumn = true };
        var (files, isListed) = FileGroup.Find(options.Pattern, directory.Path, CancellationToken.None);
        var item = session.Add(await FileGroup.CreateAsync("months", files, options, CancellationToken.None));
        await Assert.That(isListed).IsFalse();
        const string sql = "SELECT x, y, month, filename LIKE '%.csv' FROM ";
        await Assert.That(await SessionReader.TextAsync(session, $"{sql}{session.Source(item)} ORDER BY x")).IsEqualTo("1|NULL|1|true;2|b|2|true");

        await WriteAsync(directory, "d/month=3/c.csv", "x\n3\n");
        await Assert.That((await session.RefreshAsync(CancellationToken.None)).Added).IsEqualTo(1);
        await Assert.That(session.Find(item)!.Detail).IsEqualTo("CSV · 3 files as one table");
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(*) FROM {session.Source(item)}")).IsEqualTo("3");
        await Assert.That(FileGroup.Find("none/*.csv", directory.Path, CancellationToken.None).Files).IsEmpty();
    }

    /// <summary>Formats that store the number of rows do not need to be read to count them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsStoredRows()
    {
        using var directory = new TemporaryDirectory();
        await SampleFiles.WriteParquetAsync(directory.File("a.parquet"));
        await SampleFiles.WriteOrcAsync(directory.File("b.orc"));
        await SampleFiles.WriteAvroAsync(directory.File("c.avro"));
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        await using var reader = session.OpenReader();
        foreach (var (_, item) in await SessionReader.ItemsAsync(session, null))
        {
            var table = await session.DescribeAsync(item, CancellationToken.None);
            var expected = await SessionReader.TextAsync(session, $"SELECT count(*) FROM {session.Source(item)}");
            await Assert.That((await reader.CountAsync(new(table, [], []), CancellationToken.None)).ToString(CultureInfo.InvariantCulture)).IsEqualTo(expected);
            await Assert.That(await FileCount.ReadAsync(session.Find(item)!.Origin, CancellationToken.None) is null).IsEqualTo(item.Name == "c");
        }
    }

    /// <summary>Files that belong to a lake table are not read as separate files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupsLeaveOutLakeTables()
    {
        const string pattern = "**/*.parquet";
        using var directory = new TemporaryDirectory();
        await LakeTables.WriteDeltaAsync(directory.File("lake"));
        _ = Directory.CreateDirectory(directory.File("more"));
        await SampleFiles.WriteParquetAsync(directory.File("a.parquet"));
        await SampleFiles.WriteParquetAsync(directory.File("more/b.parquet"));
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var item = (await SessionReader.ItemsAsync(session, null))[pattern];
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(*) FROM {session.Source(item)}")).IsEqualTo("10");
        var (files, isListed) = FileGroup.Find(pattern, directory.Path, CancellationToken.None);
        await Assert.That((files.Count, isListed)).IsEqualTo((1 + 1, true));
    }

    /// <summary>Files that the application decodes are read one after another with their partitions, and formats cannot be mixed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CombinesDecodedFiles()
    {
        using var directory = new TemporaryDirectory();
        var paths = new List<string> { directory.File("k=1/a.avro"), directory.File("k=2/b.avro") };
        foreach (var path in paths)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await SampleFiles.WriteAvroAsync(path);
        }

        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var options = new GroupOptions { Folder = directory.Path, HasPartitions = true, HasFileColumn = true };
        _ = session.Add(await FileGroup.CreateAsync("people", paths, options, CancellationToken.None));
        await Assert.That(await SessionReader.TextAsync(session, "SELECT id, name, k, filename FROM people WHERE id = 1")).IsEqualTo("1|Ann|1|a.avro;1|Ann|2|b.avro");
        await Assert.That(() => FileGroup.CreateAsync("x", [paths[0], directory.File("t.csv")], options, CancellationToken.None)).Throws<NotSupportedException>();
    }

    /// <summary>A damaged file is listed, tells what is wrong, and does not hide the others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsDamagedFiles()
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, First, "x\n1\n");
        await WriteAsync(directory, "bad.xlsx", "this is not a workbook");
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var items = await SessionReader.ItemsAsync(session, null);
        await Assert.That(string.Join(',', items.Keys)).IsEqualTo("a.csv,bad");
        await Assert.That(items["bad"].Detail).IsEqualTo("Excel · bad.xlsx · cannot be read");
        await Assert.That(async () => await SessionReader.TextAsync(session, session.SelectSql(items["bad"]))).Throws<InvalidDataException>();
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
