// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Tests.Data.Native;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Checks directories, workbooks and queries over several files.</summary>
public sealed class FolderTests
{
    /// <summary>Name of a file in several directories.</summary>
    private const string Part = "part.csv";

    /// <summary>Rows of the Parquet file.</summary>
    private const long Three = 3;

    /// <summary>Rows of the workbook.</summary>
    private static readonly object?[][] Cells = [["id", "day", null], [1, new DateOnly(2026, 1, 31), "x"], [2, new DateOnly(2026, 2, 1), "y"]];

    /// <summary>Files are listed with their directories, and files of one format can be read as one table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsDirectories()
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, "a.csv", "id;name\n1;one\n");
        await WriteAsync(directory, "sales/year=2025/part.csv", "id;v\n1;10\n");
        await WriteAsync(directory, "sales/year=2026/part.csv", "id;v;w\n2;20;x\n");
        await WriteAsync(directory, "logs/b.jsonl", "{\"id\":2}\n");
        await WriteAsync(directory, ".hidden/c.csv", "id\n1\n");
        await WriteAsync(directory, "docs/readme.txt", "Nothing to see here.\n");
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var items = await SessionReader.ItemsAsync(session, null);
        await Assert.That(string.Join(',', items.Keys)).IsEqualTo("a.csv,logs/b.jsonl,sales/year=2025/part.csv,sales/year=2026/part.csv,**/*.csv,sales/**/*.csv");
        await Assert.That(items["sales/**/*.csv"].Detail).IsEqualTo("CSV · 2 files as one table");
        await Assert.That(session.Notice).IsNull();

        var sql = session.SelectSql(items["sales/**/*.csv"]);
        await Assert.That(await SessionReader.TextAsync(session, sql)).IsEqualTo("1|10|2025|NULL;2|20|2026|x");
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(items["sales/year=2026/part.csv"]))).IsEqualTo("2|20|x");
        const string join = "SELECT a.name, b.id FROM read_csv_auto('a.csv') AS a JOIN read_ndjson_auto('logs/b.jsonl') AS b ON b.id = a.id + 1";
        await Assert.That(await SessionReader.TextAsync(session, join)).IsEqualTo("one|2");
    }

    /// <summary>Files that are listed under a short name tell which file they are, also when several share the name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NamesFilesOfShortEntries()
    {
        using var directory = new TemporaryDirectory();
        _ = Directory.CreateDirectory(directory.File("old"));
        foreach (var name in (string[])["s.avro", "s.orc", "old/s.avro"])
        {
            var path = directory.File(name);
            await ExportFormat.ForPath(path)!.SaveAsync(SessionReader.Rows("id", "1"), path, CancellationToken.None);
        }

        await using (var file = File.Create(directory.File("book.xlsx")))
        {
            await ExcelWorkbook.WriteTypedAsync(file, Cells.ToAsyncEnumerable(), "My data", CancellationToken.None);
        }

        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var details = Array.ConvertAll([.. (await SessionReader.ItemsAsync(session, null)).Values], static item => item.Detail);
        Array.Sort(details, StringComparer.Ordinal);
        await Assert.That(string.Join(',', details))
            .IsEqualTo("Avro · old/s.avro,Avro · s.avro,Excel · book.xlsx · My data,ORC · s.orc");
    }

    /// <summary>Text files in a list keep their options, and a group of files must be UTF-8 text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangesGroupOptions()
    {
        using var directory = new TemporaryDirectory();
        await WriteAsync(directory, "1/part.csv", "a,b\n1,2\n");
        await WriteAsync(directory, "2/part.csv", "a,b\n3,4\n");
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var group = (await SessionReader.ItemsAsync(session, null))["**/*.csv"];
        var options = session.TextOptions(group)!;
        session.SetTextOptions(group, options with { HasHeader = false });
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(group))).IsEqualTo("a|b;1|2;a|b;3|4");
        await Assert.That(() => session.SetTextOptions(group, options with { Encoding = ReactiveDB.UI.Data.Files.TextEncoding.Windows })).Throws<NotSupportedException>();
        await Assert.That(() => session.SetTextOptions(group with { Name = Part }, options)).Throws<ArgumentException>();
    }

    /// <summary>Worksheets and named ranges keep their dates, and are queried by name with limits and parameters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsWorkbook()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("book.xlsx");

        await using (var file = File.Create(path))
        {
            await ExcelWorkbook.WriteTypedAsync(file, Cells.ToAsyncEnumerable(), "My data", CancellationToken.None);
        }

        const string names = """
            <definedName name="Days">'My data'!$B$1:$B$3</definedName><definedName name="Old" hidden="1">'My data'!$A$1:$A$2</definedName>
            <definedName name="Broken">#REF!</definedName>
            """;
        await WorkbookNames.AddAsync(path, names);
        await using var session = await FileSession.OpenAsync(path, CancellationToken.None);
        var items = await SessionReader.ItemsAsync(session, null);
        await Assert.That(string.Join(',', items.Keys)).IsEqualTo("My_data,Days");
        await Assert.That(items["Days"].Detail).IsEqualTo("Excel · My data!B1:B3");
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(items["My_data"]))).IsEqualTo("1|2026-01-31|x;2|2026-02-01|y");
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(items["Days"]))).IsEqualTo("2026-01-31;2026-02-01");

        await using var channel = session.OpenChannel();
        var options = new ExecutionOptions(1, new Dictionary<string, object?> { ["id"] = 0 });
        await Assert.That(await ScriptReader.RunAsync(channel, "SELECT id FROM My_data WHERE id > $id ORDER BY id DESC", options)).IsEqualTo("2;1");
        await Assert.That(await ScriptReader.RunAsync(channel, "SELECT 1 AS a; SELECT count(*) AS n FROM Days; SELECT 2 AS b")).IsEqualTo("1 / 2 / 2");
        await Assert.That(() => ScriptReader.RunAsync(channel, "SELECT * FROM My_data JOIN Days ON true")).Throws<NotSupportedException>().WithMessageContaining("Combine sources");
    }

    /// <summary>A table inside a worksheet is an entry of its own with its column names. One that fills a worksheet of its name is not shown twice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsTablesOfWorkbook()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("tables.xlsx");
        string[] names = ["id", "day", "name"];
        await using (var file = File.Create(path))
        {
            await ExcelWorkbook.WriteSheetsTypedAsync(
                file,
                [new("Year 2026", Cells[1..].ToAsyncEnumerable()) { Table = new("Orders", names) }, new("days", Cells[1..].ToAsyncEnumerable()) { Table = new("Days", names) }],
                CancellationToken.None);
        }

        await using var session = await FileSession.OpenAsync(path, CancellationToken.None);
        var items = await SessionReader.ItemsAsync(session, null);
        await Assert.That(string.Join(',', items.Keys)).IsEqualTo("Year_2026,days,Orders");
        await Assert.That(items["Orders"].Detail).IsEqualTo("Excel · table Year 2026!A1:C3");
        await Assert.That(await SessionReader.TextAsync(session, "SELECT id, day FROM Orders WHERE id > 1")).IsEqualTo("2|2026-02-01");

        await using var import = await ReactiveDB.UI.Data.Transfer.ImportSource.OpenAsync([path], CancellationToken.None);
        await Assert.That(string.Join(',', Array.ConvertAll([.. import.Items], static item => item.Name))).Contains("Year_2026,days,Orders");
    }

    /// <summary>A Parquet file is read directly with the same result as through the general reader.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT name FROM {0} WHERE id > 1", "two;NULL")]
    [Arguments("SELECT name FROM {0} WHERE id > 5", "")]
    [Arguments("SELECT count(*) AS n, max(id) AS m FROM {0}", "3|3")]
    [Arguments("SELECT id, row_number() OVER (ORDER BY id DESC) AS r FROM {0} ORDER BY id LIMIT 1", "1|3")]
    [Arguments("SELECT a.id FROM {0} AS a JOIN {0} AS b ON a.id = b.id + 1 ORDER BY 1", "2;3")]
    [Arguments("SELECT id FROM {0} WHERE id IN (SELECT max(id) FROM {0})", "3")]
    public async Task QueriesParquet(string sql, string expected)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("p.parquet");
        await ExportFormat.ForPath(path)!.SaveAsync(SessionReader.Rows("id,name", "1|one;2|two;3|NULL"), path, CancellationToken.None);
        await using var session = await FileSession.OpenAsync(path, CancellationToken.None);
        var item = (await SessionReader.ItemsAsync(session, null)).GetAt(0).Value;
        await Assert.That(item.Rows).IsEqualTo(Three);
        await Assert.That(await SessionReader.TextAsync(session, sql.Replace("{0}", session.Source(item), StringComparison.Ordinal))).IsEqualTo(expected);
    }

    /// <summary>Writes a text file and its directory.</summary>
    /// <param name="directory">Test directory.</param>
    /// <param name="name">Relative path.</param>
    /// <param name="text">Contents.</param>
    /// <returns>Completion of the write.</returns>
    private static Task WriteAsync(TemporaryDirectory directory, string name, string text)
    {
        var path = directory.File(name);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return File.WriteAllTextAsync(path, text);
    }
}
