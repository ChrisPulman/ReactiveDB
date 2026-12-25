// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Checks exports by reading every produced file through its session.</summary>
public sealed class FileTests
{
    /// <summary>Exports a result and queries the file in place.</summary>
    /// <param name="extension">File extension.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(".csv")]
    [Arguments(".json")]
    [Arguments(".jsonl")]
    [Arguments(".xlsx")]
    [Arguments(".parquet")]
    [Arguments(".arrow")]
    [Arguments(".avro")]
    public async Task ExportsAndQueriesFiles(string extension)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File($"sales{extension}");
        var rows = SessionReader.Rows("id,name,price", "1|one|1.5;2|NULL|2.5;3|three, \"3\"|3.5");
        await ExportFormat.ForPath(path)!.SaveAsync(rows, path, CancellationToken.None);
        await Assert.That(Directory.GetFiles(directory.Path).Length).IsEqualTo(1);

        await using var session = await SourceFactory.OpenPathAsync(path, CancellationToken.None);
        var table = (await SessionReader.ItemsAsync(session, null)).GetAt(0).Value;
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(session, table)).Keys)).IsEqualTo("id,name,price");
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(table))).IsEqualTo("1|one|1.5;2|NULL|2.5;3|three, \"3\"|3.5");
        var source = FileFormats.SqlSource(table.Name) ?? table.Name;
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT name FROM {source} WHERE id = 3 LIMIT 5")).IsEqualTo("three, \"3\"");
    }

    /// <summary>Text files in one directory can be joined.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinsFilesInDirectory()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File("a.csv"), "id,name\n1,one\n2,two\n");
        await File.WriteAllTextAsync(directory.File("b.jsonl"), "{\"id\":2,\"price\":5}\n");
        await File.WriteAllTextAsync(directory.File("notes.txt"), "Prose, which is not a table.\nIt is ignored.\n");
        await using var session = await SourceFactory.OpenPathAsync(directory.Path, CancellationToken.None);
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(session, null)).Keys)).IsEqualTo("a.csv,b.jsonl");
        const string sql = "SELECT a.name, b.price FROM read_csv_auto('a.csv') AS a JOIN read_ndjson_auto('b.jsonl') AS b ON a.id = b.id";
        await Assert.That(await SessionReader.TextAsync(session, sql)).IsEqualTo("two|5");
    }

    /// <summary>A text file is read while another program has it open for writing, which spreadsheets do as long as they show it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsFileThatIsOpenElsewhere()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("names.csv");
        await File.WriteAllTextAsync(path, "id,name\n1,one\n2,two\n");
        await using var editor = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        await using var session = await SourceFactory.OpenPathAsync(path, CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT name FROM read_csv_auto('names.csv') WHERE id = 2")).IsEqualTo("two");
        await using var files = await ImportSource.OpenAsync([path], CancellationToken.None);
        await Assert.That(files.Items.Count).IsEqualTo(1);
    }

    /// <summary>A failed export keeps the previous file and removes its temporary file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedExportKeepsPreviousFile()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("kept.csv");
        await File.WriteAllTextAsync(path, "previous");
        var rows = SessionReader.Rows("a", "1;2|3");
        await Assert.That(() => ExportFormat.ForPath(path)!.SaveAsync(rows, path, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("previous");
        await Assert.That(Directory.GetFiles(directory.Path).Length).IsEqualTo(1);
    }

    /// <summary>Unknown files report the supported formats.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsUnknownFiles()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("notes.pdf");
        await File.WriteAllTextAsync(path, "text");
        var error = await Assert.That(() => SourceFactory.OpenPathAsync(path, CancellationToken.None)).Throws<NotSupportedException>();
        await Assert.That(error!.Message).Contains(".parquet");
    }

    /// <summary>Lakehouse metadata cannot name files outside the table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConfinesTableFiles()
    {
        using var directory = new TemporaryDirectory();
        var root = Directory.CreateDirectory(directory.File("table")).FullName;
        var inside = Path.Combine(root, "data", "a b.parquet");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(inside)!);
        await File.WriteAllTextAsync(inside, string.Empty);
        var secret = directory.File("secret");
        await File.WriteAllTextAsync(secret, string.Empty);
        var files = new TableFiles(root, "s3://bucket/table");
        await Assert.That(files.Resolve("s3://bucket/table/data/a b.parquet")).IsEqualTo(inside);
        await Assert.That(files.Resolve("data/a%20b.parquet")).IsEqualTo(inside);
        await Assert.That(() => files.Resolve("../secret")).Throws<InvalidDataException>();
        await Assert.That(() => files.Resolve("data/%2e%2e/%2e%2e/secret")).Throws<InvalidDataException>();
        await Assert.That(() => files.Resolve(secret)).Throws<InvalidDataException>();
        if (OperatingSystem.IsWindows())
        {
            // Creating links needs a privilege that Windows accounts normally lack.
            return;
        }

        _ = File.CreateSymbolicLink(Path.Combine(root, "link"), secret);
        await Assert.That(() => files.Resolve("link")).Throws<InvalidDataException>();
    }
}
