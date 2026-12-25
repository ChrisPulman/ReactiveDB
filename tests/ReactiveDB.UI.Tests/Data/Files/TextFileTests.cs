// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using System.Text;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Checks how delimited text is recognized and read.</summary>
public sealed class TextFileTests
{
    /// <summary>Semicolon-separated text with decimal commas.</summary>
    private const string Semicolons = "id;name;price\n1;\"one; and\";1,5\n2;two;2,5\n";

    /// <summary>Column names of that text.</summary>
    private const string Names = "id,name,price";

    /// <summary>Rows of that text.</summary>
    private const string Rows = "1|one; and|1,5;2|two|2,5";

    /// <summary>The delimiter and header of a file are found.</summary>
    /// <param name="name">File name.</param>
    /// <param name="text">Contents.</param>
    /// <param name="names">Expected columns.</param>
    /// <param name="rows">Expected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a.csv", "id,name\n1,one\n", "id,name", "1|one")]
    [Arguments("a.csv", Semicolons, Names, Rows)]
    [Arguments("a.tsv", "id\tname\n1\tone, two\n", "id,name", "1|one, two")]
    [Arguments("a.txt", "id|name\r\n1|one\r\n", "id,name", "1|one")]
    [Arguments("a.csv", "1,5;2,5\n3,5;4,5\n", "column0,column1", "1,5|2,5;3,5|4,5")]
    [Arguments("a.csv", "1,one\n2,two\n", "column0,column1", "1|one;2|two")]
    [Arguments("a.csv", "id,2024,2025\n1,5,6\n", "id,2024,2025", "1|5|6")]
    [Arguments("a.csv", "name\none\n", "name", "one")]
    [Arguments("a.txt", "Dear all,\nthis is text; not a table.\n", "column0", "Dear all,;this is text; not a table.")]
    [Arguments("a.csv", "id,note\n1,\"two\nlines, \"\"quoted\"\"\"\n", "id,note", "1|two\nlines, \"quoted\"")]
    public async Task DetectsText(string name, string text, string names, string rows)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File(name);
        await File.WriteAllTextAsync(path, text);
        await CheckAsync(path, names, rows);
    }

    /// <summary>Compressed files and other encodings are read like plain UTF-8 files.</summary>
    /// <param name="extension">Compression extension.</param>
    /// <param name="encoding">Name of the encoding.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", "utf-8")]
    [Arguments("", "utf-16")]
    [Arguments("", "windows-1252")]
    [Arguments(".gz", "utf-8")]
    [Arguments(".gz", "windows-1252")]
    [Arguments(".br", "utf-8")]
    [Arguments(".zz", "utf-16")]
    public async Task ReadsCompressedText(string extension, string encoding)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File($"städte.csv{extension}");
        var decoder = encoding is "windows-1252" ? TextHead.Decoder(TextEncoding.Windows) : Encoding.GetEncoding(encoding);
        await using (var file = File.Create(path))
        {
            await using Stream output = extension switch
            {
                ".gz" => new GZipStream(file, CompressionLevel.Fastest),
                ".br" => new BrotliStream(file, CompressionLevel.Fastest),
                ".zz" => new ZLibStream(file, CompressionLevel.Fastest),
                _ => file,
            };
            await using var writer = new StreamWriter(output, decoder);
            await writer.WriteAsync("id;name\n1;Köln\n2;Zürich €\n");
        }

        await CheckAsync(path, "id,name", "1|Köln;2|Zürich €");
    }

    /// <summary>Text compressed with Zstandard is read, although this runtime may not decompress it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsZstandard()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        session.WorkingFolder = directory.Path;
        _ = await SessionReader.TextAsync(session, "COPY (SELECT * FROM (VALUES (1, 'one'), (2, 'two')) AS v(id, name)) TO 'a.csv.zst' (DELIMITER ';')");
        await CheckAsync(directory.File("a.csv.zst"), "id,name", "1|one;2|two");
    }

    /// <summary>JSON is read with every compression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsCompressedJson()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("a.jsonl.br");
        await using (var output = new BrotliStream(File.Create(path), CompressionLevel.Fastest))
        {
            await output.WriteAsync("{\"id\":1}\n{\"id\":2}\n"u8.ToArray());
        }

        await CheckAsync(path, "id", "1;2");
    }

    /// <summary>The options of a file can be changed while it is open.</summary>
    /// <param name="isUtf16">Whether the file is UTF-16, which queries cannot read in place.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ChangesOptions(bool isUtf16)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("a.csv");
        await File.WriteAllTextAsync(path, "Report\nid,name\n1,none\n2\n3,three\n", isUtf16 ? Encoding.Unicode : Encoding.UTF8);
        await using var session = await FileSession.OpenAsync(path, CancellationToken.None);
        var item = (await SessionReader.ItemsAsync(session, null)).GetAt(0).Value;
        var options = session.TextOptions(item)!;
        await Assert.That(options.Encoding is TextEncoding.Utf16).IsEqualTo(isUtf16);
        await Assert.That(() => SessionReader.TextAsync(session, session.SelectSql(item))).Throws<FormatException>();

        session.SetTextOptions(item, options with { Skip = 1, NullText = "none", IgnoreBadRows = true });
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(item))).IsEqualTo("1|NULL;3|three");
        await Assert.That((await SessionReader.ItemsAsync(session, item))["id"].Detail).IsNotEqualTo("VARCHAR");

        session.SetTextOptions(item, options with { Skip = 1, HasHeader = false, AllText = true, IgnoreBadRows = true });
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(item))).IsEqualTo("id|name;1|none;3|three");
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(session, item)).Keys)).IsEqualTo("column0,column1");
    }

    /// <summary>Queries that name a text file themselves also detect its delimiter, and errors tell what to change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DetectsTextInQueries()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File("a.csv"), Semicolons);
        await File.WriteAllTextAsync(directory.File("b.csv"), "id;x\n1;a;b\n");
        await File.WriteAllTextAsync(directory.File("c.csv"), "id;name\n1;x\n", Encoding.Unicode);
        await using var session = SourceFactory.CreateMemory(1);
        await Assert.That(() => SessionReader.TextAsync(session, "SELECT * FROM read_csv_auto('a.csv')")).Throws<InvalidOperationException>().WithMessageContaining("working folder");
        session.WorkingFolder = directory.Path;
        await Assert.That(await SessionReader.TextAsync(session, "SELECT * FROM read_csv_auto('a.csv')")).IsEqualTo(Rows);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT name FROM read_csv_auto('a*.csv', header = true) ORDER BY id DESC LIMIT 1")).IsEqualTo("two");
        await Assert.That(await SessionReader.TextAsync(session, "SELECT * FROM read_csv_auto('b.csv', delim = ',', header = true)")).IsEqualTo("1;a;b");
        await Assert.That(() => SessionReader.TextAsync(session, "SELECT * FROM read_csv_auto('b.csv')")).Throws<FormatException>().WithMessageContaining("ignore_errors");
        await Assert.That(() => SessionReader.TextAsync(session, "SELECT * FROM read_csv_auto('c.csv')")).Throws<NotSupportedException>().WithMessageContaining("source of its own");
        await Assert.That(() => SessionReader.TextAsync(session, "SELECT * FROM read_csv_auto('none.csv')")).Throws<FileNotFoundException>();
    }

    /// <summary>Opens a file, checks its columns and reads every row.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="names">Expected columns.</param>
    /// <param name="rows">Expected rows.</param>
    /// <returns>Completion of the checks.</returns>
    private static async Task CheckAsync(string path, string names, string rows)
    {
        await using var session = await SourceFactory.OpenPathAsync(path, CancellationToken.None);
        var item = (await SessionReader.ItemsAsync(session, null)).GetAt(0).Value;
        await Assert.That(item.Name).IsEqualTo(Path.GetFileName(path));
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(session, item)).Keys)).IsEqualTo(names);
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(item))).IsEqualTo(rows);
    }
}
