// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Files.Reports;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Checks what the page of a file tells about it.</summary>
public sealed class ReportTests
{
    /// <summary>Title of the names in a list of columns.</summary>
    private const string ColumnName = "Column";

    /// <summary>List with the columns.</summary>
    private const string Columns = "Columns";

    /// <summary>List with the fields.</summary>
    private const string Schema = "Schema";

    /// <summary>Compression method.</summary>
    private const string Compression = "Compression";

    /// <summary>The footer of a Parquet file is listed, and chosen nested fields and field identifiers become tables of their own.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesParquet()
    {
        using var directory = new TemporaryDirectory();
        await SampleFiles.WriteParquetAsync(directory.File("p.parquet"));
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var relation = await RelationAsync(session);
        var report = await FileReports.ReadAsync(relation, session.Folder, CancellationToken.None);
        await Assert.That(ReportText.Titles(report)).IsEqualTo("Overview,Row groups,Columns,Column chunks,Schema,Metadata,Bloom filters");
        await Assert.That(ReportText.Fact(report, "Rows")).IsEqualTo("5");
        await Assert.That(ReportText.Column(report, "Row groups", "Rows")).IsEqualTo("2,2,1");
        await Assert.That(ReportText.Column(report, Columns, ColumnName)).IsEqualTo("id,place.city,place.zone");
        await Assert.That(ReportText.Column(report, "Column chunks", Compression)).StartsWith("Gzip,Gzip");
        await Assert.That(ReportText.Column(report, Schema, "Path")).IsEqualTo("id,place,place.city,place.zone");
        await Assert.That(ReportText.Column(report, Schema, "Field id")).IsEqualTo("1,,3,");
        await Assert.That(ReportText.Column(report, "Metadata", "Value")).IsEqualTo("tests");
        await Assert.That((await ReportText.LoadAsync(report, "Bloom filters")).Note).IsEqualTo("The file has no Bloom filters.");

        var nested = session.Add(FileViews.Select(relation, new([["place", "city"], ["id"]])));
        await Assert.That(await SessionReader.TextAsync(session, "SELECT * FROM p_columns LIMIT 2")).IsEqualTo("city 0|1;city 1|NULL");
        await Assert.That(nested.Detail).IsEqualTo("Parquet · 2 chosen columns");
        _ = session.Add(FileViews.Select(relation, new([["id"]], new Dictionary<string, int> { ["key"] = 1 })));
        await Assert.That(await SessionReader.TextAsync(session, "SELECT key FROM p_columns_2 WHERE key > 3")).IsEqualTo("4;5");
    }

    /// <summary>A Bloom filter excludes values, and values that do not fit the column are explained.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TestsBloomFilter()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("bloom.parquet");
        await SampleFiles.WriteBloomAsync(path);
        await Assert.That((await BloomProbe.TestAsync(path, "x", "42", CancellationToken.None))[0]).IsTrue();
        await Assert.That((await BloomProbe.TestAsync(path, "x", "43", CancellationToken.None))[0]).IsFalse();
        await Assert.That(() => BloomProbe.TestAsync(path, "x", "many", CancellationToken.None)).Throws<InputException>().WithMessageContaining("'many'");
        await Assert.That(() => BloomProbe.TestAsync(path, "y", "1", CancellationToken.None)).Throws<InputException>();
        var filters = await ReportText.LoadAsync(await ParquetReport.ReadAsync(path, CancellationToken.None), "Bloom filters");
        await Assert.That(ReportText.Column(filters, "Bytes")).IsEqualTo("32");
    }

    /// <summary>Stripes and types of an ORC file are listed, and columns can be chosen.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesOrc()
    {
        using var directory = new TemporaryDirectory();
        await SampleFiles.WriteOrcAsync(directory.File("o.orc"));
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var relation = await RelationAsync(session);
        var report = await FileReports.ReadAsync(relation, session.Folder, CancellationToken.None);
        await Assert.That(ReportText.Titles(report)).IsEqualTo("Overview,Stripes,Columns,Schema");
        await Assert.That(ReportText.Column(report, "Stripes", "Rows")).IsEqualTo("2,1");
        await Assert.That(ReportText.Column(report, Schema, "Type")).IsEqualTo("bigint,string");
        await Assert.That(ReportText.Fact(report, Compression)).IsNotNull();
        _ = session.Add(FileViews.Select(relation, new([["name"]])));
        await Assert.That(await SessionReader.TextAsync(session, "SELECT * FROM o_columns")).IsEqualTo("a;NULL;c");
    }

    /// <summary>Statistics of ORC columns become values, and ones that no value can have stay empty.</summary>
    /// <param name="kind">Type of the column.</param>
    /// <param name="minimum">Stored smallest value.</param>
    /// <param name="maximum">Stored largest value.</param>
    /// <param name="expected">Smallest value, largest value and sum.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("integer", -3L, 5L, "-3|5|1")]
    [Arguments("real", -3L, 5L, "-3|5|")]
    [Arguments("text", 0L, 7L, "a|c|7")]
    [Arguments("date", 0L, 1L, "1970-01-01|1970-01-02|")]
    [Arguments("date", int.MinValue, int.MaxValue, "||")]
    [Arguments("timestamp", 1_000L, 2_000L, "1970-01-01 00:00:01|1970-01-01 00:00:02|")]
    [Arguments("timestamp", long.MinValue, long.MaxValue, "||")]
    [Arguments("binary", 0L, 9L, "||9")]
    [Arguments("other", 0L, 0L, "||")]
    public async Task ReadsOrcStatistics(string kind, long minimum, long maximum, string expected)
    {
        var range = OrcRange.Of(kind switch
        {
            "integer" => new() { Integer = new(minimum, maximum, 1) },
            "real" => new() { FloatingPoint = new(minimum, maximum, null) },
            "text" => new() { Text = new("a", null, maximum, null, "c") },
            "date" => new() { Date = new((int)minimum, (int)maximum) },
            "timestamp" => new() { Timestamp = new(0, 0, minimum, maximum, null, null) },
            "binary" => new() { BinarySum = maximum },
            _ => new OrcColumnStatistics(),
        });
        await Assert.That($"{CellText.Format(range.Minimum)}|{CellText.Format(range.Maximum)}|{CellText.Format(range.Sum)}").IsEqualTo(expected);
    }

    /// <summary>Statistics of an ORC file are listed beside the names of its columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsOrcStatistics()
    {
        const int structure = 12;
        const int rows = 3;
        const int second = 2;
        var column = new OrcType((int)OrcColumnKind.Long, [], []);
        var metadata = new OrcMetadata(rows, [], [new(structure, [1, second], ["n", "t"]), column, column])
        {
            Statistics = [new(), new() { NumberOfValues = 1, Integer = new(1, second, rows) }, new()],
        };
        var schema = FileSchemas.Orc(metadata.Types);
        var list = OrcReport.Columns(metadata, schema);
        await Assert.That(ReportText.Column(list, ColumnName)).IsEqualTo("n,t");
        await Assert.That(ReportText.Column(list, "Missing values")).IsEqualTo("2,");
        await Assert.That(ReportText.Column(list, "Largest")).IsEqualTo("2,");
        await Assert.That(OrcReport.Columns(metadata with { Statistics = [] }, schema).Note).IsEqualTo("The file has no statistics.");
    }

    /// <summary>Header, schema and blocks of an Avro file are listed, and its rows can be read with other names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesAvro()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("a.avro");
        await SampleFiles.WriteAvroAsync(path);
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var relation = await RelationAsync(session);
        var report = await FileReports.ReadAsync(relation, session.Folder, CancellationToken.None);
        await Assert.That(ReportText.Titles(report)).IsEqualTo("Overview,Schema,Schema as JSON,Metadata,Blocks");
        await Assert.That(ReportText.Fact(report, Compression)).IsEqualTo("deflate");
        await Assert.That(ReportText.Column(report, Schema, "Path")).IsEqualTo("id,name,place,place.city");
        await Assert.That(ReportText.Column(await ReportText.LoadAsync(report, "Blocks"), "Rows")).IsEqualTo("2");

        await using var stream = File.OpenRead(path);
        var schema = AvroSchema.Select((await AvroHeader.ReadAsync(stream, CancellationToken.None)).Schema, [("name", "person"), ("id", "id")]);
        var item = session.Add(FileViews.Convert(relation, schema));
        await Assert.That(await SessionReader.TextAsync(session, "SELECT person, id FROM a_converted")).IsEqualTo("Ann|1;NULL|2");
        await Assert.That(ReportText.Titles(await FileReports.ReadAsync(session.Find(item)!, session.Folder, CancellationToken.None))).Contains("Schema in use");
    }

    /// <summary>Batches of an Arrow file and worksheets of a workbook are counted on demand.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesArrowAndExcel()
    {
        using var directory = new TemporaryDirectory();
        await SaveAsync(directory.File("a.arrow"));
        await using (var session = await FileSession.OpenAsync(directory.File("a.arrow"), CancellationToken.None))
        {
            var report = await FileReports.ReadAsync(await RelationAsync(session), session.Folder, CancellationToken.None);
            await Assert.That(ReportText.Column(report, Columns, ColumnName)).IsEqualTo("id,name");
            await Assert.That(ReportText.Column(report, Columns, "Type of the values")).IsEqualTo("INTEGER,VARCHAR");
            await Assert.That((await ReportText.LoadAsync(report, "Batches")).Note).StartsWith("3 rows in 1 batch");
        }

        await SaveAsync(directory.File("b.xlsx"));
        await using var workbook = await FileSession.OpenAsync(directory.File("b.xlsx"), CancellationToken.None);
        var description = await FileReports.ReadAsync(await RelationAsync(workbook), workbook.Folder, CancellationToken.None);
        await Assert.That(ReportText.Titles(description)).IsEqualTo("Overview,Worksheets,Tables,Names");
        await Assert.That(ReportText.Column(await ReportText.LoadAsync(description, "Worksheets"), "Columns in use")).IsEqualTo("A to B");
        await Assert.That(ReportText.Column(await ReportText.LoadAsync(description, "Tables"), "Cells")).IsEqualTo("A1:B4");
    }

    /// <summary>Options, first lines and rejected lines of a text file are listed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesText()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("t.csv");
        await File.WriteAllTextAsync(path, "# made by hand\nid;name\n1;one\n2\n3;three;extra\n4;four\n");
        await using var session = await FileSession.OpenAsync(path, CancellationToken.None);
        var item = (await SessionReader.ItemsAsync(session, null)).GetAt(0).Value;
        session.SetTextOptions(item, new() { Delimiter = ';', Skip = 1, IgnoreBadRows = true });
        var report = await FileReports.ReadAsync(session.Find(item)!, session.Folder, CancellationToken.None);
        await Assert.That(ReportText.Column(report, "Options", "In use")).StartsWith("Semicolon ;,");
        await Assert.That(ReportText.Column(report, "First lines", "Text")).StartsWith("# made by hand,id;name,1;one");
        var rejected = await ReportText.LoadAsync(report, "Rejected lines");
        await Assert.That(ReportText.Column(rejected, "Record")).IsEqualTo("3,4");
        await Assert.That(ReportText.Column(rejected, "Problem")).IsEqualTo("Only 1 field,3 fields, which are too many");
        await Assert.That(ReportText.Column(rejected, "Text")).IsEqualTo("2,3;three;extra");
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(item))).IsEqualTo("1|one;4|four");

        TextColumn[] columns = [new("a", "INTEGER"), new("b", "INTEGER")];
        session.SetTextOptions(item, new() { Delimiter = ';', Skip = 1, IgnoreBadRows = true, Columns = columns });
        var typed = await RejectedRows.ReadAsync(session.Find(item)!.Text!, new Progress<string>(), CancellationToken.None);
        await Assert.That(typed.Count).IsEqualTo(typed.Rows.Count);
        await Assert.That(typed.Rows[0].Reason).IsEqualTo("'one' has the wrong type");
    }

    /// <summary>The arrangement of JSON objects is recognized, and an object can stay whole.</summary>
    /// <param name="text">Contents.</param>
    /// <param name="layout">Expected description.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("{\"a\":1}\n{\"a\":2}\n", "One object per line")]
    [Arguments("[{\"a\":1},{\"a\":2}]", "A list of objects")]
    [Arguments("{\n\"a\":1\n}", "One object")]
    public async Task DescribesJson(string text, string layout)
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File("j.json"), text);
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var item = (await SessionReader.ItemsAsync(session, null)).GetAt(0).Value;
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(item))).StartsWith("1");
        session.SetJson(item, JsonLayout.Whole);
        await Assert.That(ReportText.Fact(await FileReports.ReadAsync(session.Find(item)!, session.Folder, CancellationToken.None), "Contents")).IsEqualTo(layout);
        var whole = await SessionReader.TextAsync(session, session.SelectSql(item));
        await Assert.That(whole.Replace(" ", string.Empty, StringComparison.Ordinal).ReplaceLineEndings(string.Empty)).StartsWith("{\"a\":1}");
        session.SetJson(item, JsonLayout.Members);
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(item))).StartsWith("1");
    }

    /// <summary>Gets the first relation of a session.</summary>
    /// <param name="session">Session.</param>
    /// <returns>The relation.</returns>
    private static async Task<FileRelation> RelationAsync(FileSession session) => session.Find((await SessionReader.ItemsAsync(session, null)).GetAt(0).Value)!;

    /// <summary>Saves three rows.</summary>
    /// <param name="path">Full path, whose extension selects the format.</param>
    /// <returns>Completion of the write.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task SaveAsync(string path) => ExportFormat.ForPath(path)!.SaveAsync(SessionReader.Rows("id,name", "1|one;2|two;3|NULL"), path, CancellationToken.None);
}
