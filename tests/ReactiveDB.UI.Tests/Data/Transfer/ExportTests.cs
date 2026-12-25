// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks that files hold the exact values and types of the exported rows.</summary>
public sealed class ExportTests
{
    /// <summary>Name of the table.</summary>
    private const string Items = "items";

    /// <summary>Name of a text file.</summary>
    private const string CsvFile = "items.csv";

    /// <summary>Name of a Markdown file.</summary>
    private const string MarkdownFile = "items.md";

    /// <summary>Name of a web page.</summary>
    private const string PageFile = "items.html";

    /// <summary>Name of a workbook.</summary>
    private const string WorkbookFile = "items.xlsx";

    /// <summary>Rows of the table.</summary>
    private const int Rows = 3;

    /// <summary>One table with every common type, missing values and values at the limits.</summary>
    private const string Script = """
        CREATE TABLE items (
            id INTEGER PRIMARY KEY, big BIGINT, flag BOOLEAN, price DECIMAL(12,3), ratio DOUBLE, name VARCHAR, day DATE, hour TIME, moment TIMESTAMP, instant TIMESTAMPTZ,
            code UUID, bytes BLOB, limit VARCHAR);
        INSERT INTO items VALUES
            (1, 9007199254740993, true, 1234567.125, 0.1, 'one', DATE '2026-01-31', TIME '14:30:15.123456', TIMESTAMP '2026-01-31 14:30:15.123456',
             TIMESTAMPTZ '2026-01-31 14:30:15+00:00', UUID '123e4567-e89b-12d3-a456-426614174000', unhex('00FF41'), 'x'),
            (2, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL),
            (3, -5, false, -0.001, -2.5, 'a|b, "c" <d>', DATE '1999-12-31', TIME '00:00:00', TIMESTAMP '1960-02-29 00:00:00', TIMESTAMPTZ '1960-02-29 23:59:59+00:00',
             UUID '00000000-0000-0000-0000-000000000001', unhex(''), '');
        """;

    /// <summary>Typed formats return the same values.</summary>
    /// <param name="extension">File extension.</param>
    /// <param name="orc">Compression of an ORC file.</param>
    /// <param name="arrow">Compression of an Arrow file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(".parquet", OrcCompression.Zstandard, ArrowIpcCompression.None)]
    [Arguments(".avro", OrcCompression.Zstandard, ArrowIpcCompression.None)]
    [Arguments(".orc", OrcCompression.Zstandard, ArrowIpcCompression.None)]
    [Arguments(".arrow", OrcCompression.Zstandard, ArrowIpcCompression.None)]
    [Arguments(".orc", OrcCompression.None, ArrowIpcCompression.None)]
    [Arguments(".orc", OrcCompression.Zlib, ArrowIpcCompression.None)]
    [Arguments(".orc", OrcCompression.Snappy, ArrowIpcCompression.None)]
    [Arguments(".orc", OrcCompression.Lz4, ArrowIpcCompression.None)]
    [Arguments(".arrow", OrcCompression.Zstandard, ArrowIpcCompression.Lz4)]
    [Arguments(".arrow", OrcCompression.Zstandard, ArrowIpcCompression.Zstandard)]
    public async Task TypedFilesKeepValues(string extension, OrcCompression orc, ArrowIpcCompression arrow)
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var path = directory.File($"items{extension}");
        var result = await SaveAsync(session, path, ExportOptions.Default with { OrcCodec = orc, ArrowCodec = arrow });
        await Assert.That(result.Rows).IsEqualTo(Rows);

        await using var file = await FileSession.OpenAsync(path, CancellationToken.None);
        var relation = (await SessionReader.ItemsAsync(file, null)).GetAt(0).Value;
        var stored = await SessionReader.TextAsync(file, file.SelectSql(relation));
        var expected = await SessionReader.TextAsync(session, "SELECT * FROM items ORDER BY id");
        await Assert.That(Plain(stored)).IsEqualTo(Plain(expected));
    }

    /// <summary>Filters of a Parquet file rule out missing values, keep the present ones and grow with the rows.</summary>
    /// <param name="rows">Rows in the table.</param>
    /// <param name="group">Rows in a row group.</param>
    /// <param name="bytes">Expected size of one filter.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(5000, 2000, 2528)]
    [Arguments(3, 50_000, 1280)]
    [Arguments(3, 1, 32)]
    public async Task ParquetFiltersRuleOutValues(int rows, int group, int bytes)
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync($"CREATE TABLE items AS SELECT i * 2 AS id, 'name ' || i AS name FROM range({rows}) t(i)", CancellationToken.None);
        var path = directory.File("items.parquet");
        _ = await SaveAsync(session, path, ExportOptions.Default with { GroupRows = group, HasFilters = true, HasChecksums = true });
        await using var stream = File.OpenRead(path);
        var filters = await Parquet.ReadBloomFiltersAsync(stream, ["id"], CancellationToken.None);
        await Assert.That(filters.Count).IsEqualTo(((rows - 1) / group) + 1);
        await Assert.That(filters[0]!.ToBytes().Length).IsEqualTo(bytes);
        const int missing = 1000;
        const int most = 50;
        var unexpected = 0;
        for (var id = 0L; id < Math.Min(rows, group); id++)
        {
            await Assert.That(filters[0]!.MightContain(BitConverter.GetBytes(id + id))).IsTrue();
        }

        for (var id = 0L; id < missing; id++)
        {
            unexpected += filters[0]!.MightContain(BitConverter.GetBytes(id + id + 1)) ? 1 : 0;
        }

        await Assert.That(unexpected).IsLessThan(most);
    }

    /// <summary>A worksheet keeps numbers and dates and writes everything else as text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WorkbooksKeepTypes()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var path = directory.File(WorkbookFile);
        _ = await SaveAsync(session, path, ExportOptions.Default);
        await using var file = await FileSession.OpenAsync(path, CancellationToken.None);
        var row = await SessionReader.FirstAsync(file, file.SelectSql((await SessionReader.ItemsAsync(file, null)).GetAt(0).Value));
        await Assert.That(row[1]).IsEqualTo("9007199254740993");
        await Assert.That(row[2]).IsTrue();
        await Assert.That(CellText.Format(row[3])).IsEqualTo("1234567.125");
        await Assert.That(CellText.Format(row[8])).StartsWith("2026-01-31 14:30:15.12");
    }

    /// <summary>A worksheet is a table that formulas can name, unless the user wants plain cells.</summary>
    /// <param name="name">Name of the source.</param>
    /// <param name="expected">Name of the table, or an empty string for none.</param>
    /// <param name="isTable">Whether tables are wanted.</param>
    /// <param name="hasHeader">Whether the columns are named.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("sales", "sales", true, true)]
    [Arguments("sales 2026", "sales_2026", true, true)]
    [Arguments("2026", "Table_2026", true, true)]
    [Arguments("T1", "T1_table", true, true)]
    [Arguments("r12c5", "r12c5_table", true, true)]
    [Arguments("C", "C_table", true, true)]
    [Arguments("sales", "", false, true)]
    [Arguments("sales", "", true, false)]
    public async Task WorksheetsAreTables(string name, string expected, bool isTable, bool hasHeader)
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("sales.xlsx");
        var names = new ColumnNames();
        names.Set(["id", " ", "ID"]);
        object?[][] rows = [["a", "b", null], ["c", "d", "e"]];
        var file = new ExportFile(path, [token => TransferSource.FromAsync(name, names, _ => rows.ToAsyncEnumerable(), token)]);
        var options = ExportOptions.Default with { IsTable = isTable, HasHeader = hasHeader };
        _ = await ExportRun.SaveAsync(ExportFormat.ForPath(path)!, options, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
        await using var stream = File.OpenRead(path);
        var found = new List<string>();
        foreach (var table in await ExcelWorkbook.ReadTablesAsync(stream))
        {
            found.Add($"{table.Name}|{table.Reference}|{string.Join(',', table.Columns)}");
        }

        await Assert.That(string.Join(';', found)).IsEqualTo(expected.Length == 0 ? string.Empty : $"{expected}|A1:C3|id,Column,ID_2");
    }

    /// <summary>A query that runs again for an export receives the values that were entered for it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedQueryKeepsValues()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var offer = new RowsOffer(Items, session, null, "SELECT id, name FROM items WHERE name = $name", null) { Parameters = new Dictionary<string, object?> { ["name"] = "one" } };
        var file = new ExportFile(directory.File(CsvFile), [token => ExportDialog.OpenAsync(offer, false, token)]);
        _ = await ExportRun.SaveAsync(ExportFormat.ForPath(file.Path)!, ExportOptions.Default, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
        await Assert.That((await File.ReadAllTextAsync(file.Path)).ReplaceLineEndings("\n").Trim()).IsEqualTo("id,name\n1,one");
    }

    /// <summary>A SQL script recreates the table in the same kind of database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScriptRecreatesTable()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var path = directory.File("items.sql");
        _ = await SaveAsync(session, path, ExportOptions.Default with { HasDefinition = true });
        await using var other = SourceFactory.CreateMemory(1);
        _ = await other.ExecuteAsync(await File.ReadAllTextAsync(path), CancellationToken.None);
        const string all = "SELECT * FROM items ORDER BY id";
        await Assert.That(await SessionReader.TextAsync(other, all)).IsEqualTo(await SessionReader.TextAsync(session, all));
    }

    /// <summary>A SQL script for another adapter runs there and stores the same values.</summary>
    /// <param name="adapter">Adapter that runs the script.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Servers.Sqlite)]
    [Arguments(Servers.PostgreSql)]
    [Arguments(Servers.MySql)]
    [Arguments(Servers.SqlServer)]
    public async Task ScriptRunsOnOtherAdapters(string adapter)
    {
        if (await Servers.TryOpenAsync(adapter) is not { } scope)
        {
            return;
        }

        await using var closing = scope;
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var path = directory.File("items.sql");
        _ = await SaveAsync(session, path, ExportOptions.Default with { HasDefinition = true, Provider = TransferSource.ProviderOf(scope.Session) });
        var use = adapter switch
        {
            Servers.PostgreSql => $"SET search_path TO {scope.Schema};\n",
            Servers.MySql => $"USE {scope.Schema};\n",
            _ => string.Empty,
        };
        _ = await scope.Session.ExecuteAsync(use + await File.ReadAllTextAsync(path), CancellationToken.None);
        var plan = ComparePlan.Suggest(
            await CompareTable.OpenAsync(new(session, new(CatalogKind.Table, Items)), CancellationToken.None),
            await CompareTable.OpenAsync(new(scope.Session, new(CatalogKind.Table, Items) { Schema = scope.Schema }), CancellationToken.None));
        using var differences = new DifferenceStore(plan);
        await differences.FillAsync(new Progress<ReactiveDB.UI.Data.Editing.CompareCounts>(), CancellationToken.None);
        var rows = new DifferenceRows(differences, DifferenceKinds.All, false);
        await Assert.That(await SessionReader.TextAsync(((IRowSource)rows).ScanAsync(0, rows.Count, CancellationToken.None))).IsEqualTo(string.Empty);
        await Assert.That(differences.Counts.Right).IsEqualTo(Rows);
        await Assert.That(plan.Columns.Count).IsEqualTo(plan.Left.Side.Table.Columns.Count);
    }

    /// <summary>The options of delimited text are applied.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TextUsesOptions()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var path = directory.File("items.csv.gz");
        var options = ExportOptions.Default with
        {
            Delimiter = ';',
            HasHeader = false,
            NullText = "none",
            TimePattern = "dd.MM.yyyy HH:mm",
            DecimalSign = ',',
            Compression = QueryCompression.GZip,
        };
        _ = await SaveAsync(session, path, options, ["id", "price", "day", "moment", "name"]);
        await using var stream = new GZipStream(File.OpenRead(path), CompressionMode.Decompress);
        using var reader = new StreamReader(stream);
        await Assert.That((await reader.ReadToEndAsync()).ReplaceLineEndings("\n"))
            .IsEqualTo("1;1234567,125;31.01.2026;31.01.2026 14:30;one\n2;none;none;none;none\n3;-0,001;31.12.1999;29.02.1960 00:00;\"a|b, \"\"c\"\" <d>\"\n");
    }

    /// <summary>Markdown and web pages escape the characters that they use themselves.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MarkupIsEscaped()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        _ = await SaveAsync(session, directory.File(MarkdownFile), ExportOptions.Default, ["id", "name"]);
        _ = await SaveAsync(session, directory.File(PageFile), ExportOptions.Default, ["id", "name"]);
        await Assert.That(await File.ReadAllTextAsync(directory.File(MarkdownFile)))
            .IsEqualTo("| id | name |\n| ---: | --- |\n| 1 | one |\n| 2 |  |\n| 3 | a\\|b, \"c\" &lt;d> |\n");
        await Assert.That(await File.ReadAllTextAsync(directory.File(PageFile))).Contains("<tr><td class=\"n\">3</td><td>a|b, &quot;c&quot; &lt;d&gt;</td></tr>");
        _ = await session.ExecuteAsync("UPDATE items SET name = '*a* `b` &lt;\rc'", CancellationToken.None);
        _ = await SaveAsync(session, directory.File("marks.md"), ExportOptions.Default, ["name"]);
        await Assert.That(await File.ReadAllTextAsync(directory.File("marks.md"))).Contains("| \\*a\\* \\`b\\` &amp;lt;<br>c |\n");
    }

    /// <summary>Values that somebody else wrote cannot become links, pictures, tags or scripts in Markdown and in web pages.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ForeignValuesStayText()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE items (id INTEGER, name VARCHAR)", CancellationToken.None);
        _ = await session.ExecuteAsync(
            "INSERT INTO items VALUES (1, '<script>alert(1)</script>|'), (2, '![x](https://a.example/p.png) ~~y~~'), (3, '_z_ order_id'), (4, '\"><img src=x onerror=alert(1)>')",
            CancellationToken.None);
        foreach (var name in new[] { MarkdownFile, PageFile })
        {
            var file = new ExportFile(directory.File(name), [token => TransferSource.FromQueryAsync(session, Items, "SELECT id AS \"<b>id</b>\", name FROM items ORDER BY id", null, token)]);
            _ = await ExportRun.SaveAsync(ExportFormat.ForPath(name)!, ExportOptions.Default, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
        }

        var markdown = await File.ReadAllTextAsync(directory.File(MarkdownFile));
        await Assert.That(markdown).Contains("| &lt;b>id&lt;/b> |").And.Contains("| 1 | &lt;script>alert(1)&lt;/script>\\| |");
        await Assert.That(markdown).Contains("| 2 | !\\[x](https://a.example/p.png) \\~\\~y\\~\\~ |").And.Contains("| 3 | \\_z\\_ order_id |");
        var page = await File.ReadAllTextAsync(directory.File(PageFile));
        await Assert.That(page).DoesNotContain("<script").And.DoesNotContain("<img").And.DoesNotContain("<b>");
        await Assert.That(page).Contains("<td>&lt;script&gt;alert(1)&lt;/script&gt;|</td>");
    }

    /// <summary>A text that starts like a formula is written as it is. In a workbook, it is a text and not a formula.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FormulasAreWrittenAsText()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE items (id INTEGER, name VARCHAR)", CancellationToken.None);
        _ = await session.ExecuteAsync("INSERT INTO items VALUES (1, '=1+1'), (2, '+1'), (3, '-1'), (4, '@SUM(1)'), (5, '=HYPERLINK(\"http://a.example\")')", CancellationToken.None);
        _ = await SaveAsync(session, directory.File("items.csv"), ExportOptions.Default);
        await Assert.That((await File.ReadAllTextAsync(directory.File("items.csv"))).ReplaceLineEndings("\n"))
            .IsEqualTo("id,name\n1,=1+1\n2,+1\n3,-1\n4,@SUM(1)\n5,\"=HYPERLINK(\"\"http://a.example\"\")\"\n");
        _ = await SaveAsync(session, directory.File(WorkbookFile), ExportOptions.Default);
        await using var archive = await System.IO.Compression.ZipFile.OpenReadAsync(directory.File(WorkbookFile), CancellationToken.None);
        using var reader = new StreamReader(await archive.GetEntry("xl/worksheets/sheet1.xml")!.OpenAsync(CancellationToken.None));
        var sheet = await reader.ReadToEndAsync();
        await Assert.That(sheet).Contains("=1+1").And.Contains("@SUM(1)").And.DoesNotContain("<f>").And.DoesNotContain("<f ");
    }

    /// <summary>Received rows of a whole table keep the declared types and keys, also when the values alone suggest others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReceivedRowsKeepTheirTypes()
    {
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE items (id BIGINT PRIMARY KEY, price DECIMAL(12,3), note DATE)", CancellationToken.None);
        using var rows = new RowList("id", "price", "note");
        rows.Replace([[1L, decimal.One, null]]);
        var item = new CatalogItem(CatalogKind.Table, Items);
        var offer = new RowsOffer(Items, session, item, session.SelectSql(item), rows) { IsComplete = true };
        var received = await TransferSource.FromReceivedAsync(offer, rows, CancellationToken.None);
        var raw = await RawRows.FromAsync(received, CancellationToken.None);
        await Assert.That(string.Join('|', Array.ConvertAll(ImportMapping.ForNew(raw, CultureInfo.InvariantCulture, null), static column => $"{column.Type} {column.IsKey}")))
            .IsEqualTo("BIGINT True|DECIMAL(12,3) False|DATE False");
        await Assert.That(await SessionReader.TextAsync(received.ReadAsync(CancellationToken.None))).IsEqualTo("1|1|NULL");
        var part = await TransferSource.FromReceivedAsync(offer with { Sql = "SELECT id, price, note FROM items WHERE id = 1" }, rows, CancellationToken.None);
        await Assert.That(part.Table).IsNull();
    }

    /// <summary>A long table is divided into numbered files, and a short one keeps its name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DividesFiles()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var result = await SaveAsync(session, directory.File(CsvFile), ExportOptions.Default with { PartRows = Rows - 1 }, ["id"]);
        await Assert.That(Names(result)).IsEqualTo("items-001.csv,items-002.csv");
        await Assert.That((await File.ReadAllTextAsync(directory.File("items-002.csv"))).ReplaceLineEndings("\n")).IsEqualTo("id\n3\n");
        var path = directory.File("whole.csv");
        result = await SaveAsync(session, path, ExportOptions.Default with { PartRows = Rows }, ["moment"]);
        await Assert.That(Names(result)).IsEqualTo(Path.GetFileName(path));
        await Assert.That((await File.ReadAllTextAsync(path)).ReplaceLineEndings("\n"))
            .IsEqualTo("moment\n2026-01-31 14:30:15.123456\n\n1960-02-29 00:00:00\n");
        await Assert.That(Directory.GetFiles(directory.Path).Length).IsEqualTo(Rows);
    }

    /// <summary>A value that does not fit the type of the first rows widens the column instead of failing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LaterValuesWidenColumns()
    {
        using var directory = new TemporaryDirectory();
        await using var server = await Servers.OpenAsync(Servers.Sqlite);
        var session = server.Session;
        _ = await session.ExecuteAsync("CREATE TABLE mixed (id INTEGER, value INTEGER); INSERT INTO mixed VALUES (1, 5), (2, 2.5), (3, 'word');", CancellationToken.None);
        var target = directory.File("mixed.parquet");
        var item = new CatalogItem(CatalogKind.Table, "mixed", "main");
        var file = new ExportFile(target, [token => TransferSource.FromRelationAsync(session, item, token)]);
        _ = await ExportRun.SaveAsync(ExportFormat.ForPath(target)!, ExportOptions.Default, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
        await using var stored = await FileSession.OpenAsync(target, CancellationToken.None);
        await Assert.That(await SessionReader.TextAsync(stored, stored.SelectSql(new(CatalogKind.Table, "mixed.parquet")))).IsEqualTo("1|5;2|2.5;3|word");
    }

    /// <summary>An existing file is kept unless it may be replaced.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsExistingFiles()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        var path = directory.File(CsvFile);
        await File.WriteAllTextAsync(path, "kept");
        var file = new ExportFile(path, [token => TransferSource.FromRelationAsync(session, new(CatalogKind.Table, Items), token)]);
        await Assert.That(() => ExportRun.SaveAsync(ExportFormat.Csv, ExportOptions.Default, [file], false, new Progress<WorkProgress>(), CancellationToken.None))
            .Throws<InputException>();
        await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("kept");
        await Assert.That(Directory.GetFiles(directory.Path).Length).IsEqualTo(1);
    }

    /// <summary>When one of several files cannot be put in place, the others get their earlier content back and new ones disappear.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FailedFileUndoesTheOthers()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync(Script, CancellationToken.None);
        string[] names = ["present.csv", "new.csv", "taken.csv", "last.csv"];
        var files = Array.ConvertAll(names, name => new ExportFile(directory.File(name), [token => TransferSource.FromRelationAsync(session, new(CatalogKind.Table, Items), token)]));
        await File.WriteAllTextAsync(files[0].Path, "kept");
        await File.WriteAllTextAsync(files[^1].Path, "kept too");

        // A folder with the name of a file refuses the file only when everything is written.
        _ = Directory.CreateDirectory(files[2].Path);
        var error = await Assert.That(() => ExportRun.SaveAsync(ExportFormat.Csv, ExportOptions.Default, files, true, new Progress<WorkProgress>(), CancellationToken.None))
            .Throws<InputException>();
        await Assert.That(error!.Message).StartsWith("'taken.csv' could not be written. No file was changed.");
        await Assert.That(await File.ReadAllTextAsync(files[0].Path)).IsEqualTo("kept");
        await Assert.That(await File.ReadAllTextAsync(files[^1].Path)).IsEqualTo("kept too");
        await Assert.That(Directory.GetFiles(directory.Path)).IsEquivalentTo([files[0].Path, files[^1].Path]);
        Directory.Delete(files[2].Path);
        var result = await ExportRun.SaveAsync(ExportFormat.Csv, ExportOptions.Default, files, true, new Progress<WorkProgress>(), CancellationToken.None);
        await Assert.That(Names(result)).IsEqualTo(string.Join(',', names));
        await Assert.That(await File.ReadAllTextAsync(files[0].Path)).StartsWith("id,big");
        await Assert.That(Directory.GetFiles(directory.Path).Length).IsEqualTo(names.Length);
    }

    /// <summary>Several tables fill one workbook with a worksheet for each.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WorkbookHoldsSeveralTables()
    {
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync($"{Script} CREATE TABLE empty (a INTEGER); CREATE VIEW few AS SELECT id FROM items;", CancellationToken.None);
        var path = directory.File("all.xlsx");
        string[] names = ["items", "empty", "few"];
        var tables = Array.ConvertAll(names, name => (Func<CancellationToken, Task<TransferRows>>)(token =>
            TransferSource.FromRelationAsync(session, new(name == "few" ? CatalogKind.View : CatalogKind.Table, name), token)));
        var result = await ExportRun.SaveAsync(ExportFormat.ForPath(path)!, ExportOptions.Default, [new(path, tables)], false, new Progress<WorkProgress>(), CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(Rows + Rows);
        await using var file = await FileSession.OpenAsync(path, CancellationToken.None);
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(file, null)).Keys)).IsEqualTo("items,empty,few");
    }

    /// <summary>Removes the parts of times that readers of some formats write differently.</summary>
    /// <param name="text">Rows.</param>
    /// <returns>Comparable text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Plain(string text) => text.Replace("+00:00", string.Empty, StringComparison.Ordinal).Replace(" 00:00:00", string.Empty, StringComparison.Ordinal);

    /// <summary>Lists the names of the written files.</summary>
    /// <param name="result">What was written.</param>
    /// <returns>Names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Names(ExportResult result) => string.Join(',', Array.ConvertAll<string, string>([.. result.Files], Path.GetFileName!));

    /// <summary>Exports the table of the script.</summary>
    /// <param name="session">Database.</param>
    /// <param name="path">Destination.</param>
    /// <param name="options">Options.</param>
    /// <param name="columns">Chosen columns, or null for all.</param>
    /// <returns>What was written.</returns>
    private static Task<ExportResult> SaveAsync(NativeSession session, string path, ExportOptions options, string[]? columns = null)
    {
        var file = new ExportFile(path, [async token =>
        {
            var rows = await TransferSource.FromRelationAsync(session, new(CatalogKind.Table, Items), token);
            return columns is null ? rows : rows.Select(columns);
        },]);
        return ExportRun.SaveAsync(ExportFormat.ForPath(path)!, options, [file], false, new Progress<WorkProgress>(), CancellationToken.None);
    }
}
