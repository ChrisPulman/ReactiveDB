// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Files.Lake;
using ReactiveDB.UI.Data.Files.Reports;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Checks lake tables, their older states and their descriptions.</summary>
public sealed class LakeTests
{
    /// <summary>Name of the table.</summary>
    private const string Orders = "orders";

    /// <summary>All rows of the first snapshot.</summary>
    private const string FirstRows = "1|north;2|south;3|north;4|south;5|north";

    /// <summary>Rows deleted by position and by value are not shown, and older snapshots, tags and branches can be opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsIcebergDeletes()
    {
        using var directory = new TemporaryDirectory();
        await LakeTables.WriteIcebergAsync(directory.File(Orders));
        await using var session = await FileSession.OpenAsync(directory.Path, CancellationToken.None);
        var table = (await SessionReader.ItemsAsync(session, null))[Orders];
        await Assert.That(await SessionReader.TextAsync(session, session.SelectSql(table))).IsEqualTo("1|north;3|north;5|north");

        var relation = session.Find(table)!;
        await Assert.That(await RowsAsync(session, FileViews.At(relation, new(LakeTables.First)))).IsEqualTo(FirstRows);
        await Assert.That(await RowsAsync(session, FileViews.At(relation, new(null, "v1")))).IsEqualTo(FirstRows);
        await Assert.That(await RowsAsync(session, FileViews.At(relation, new(null, "main")))).IsEqualTo("1|north;3|north;5|north");
        await Assert.That(string.Join(',', (await SessionReader.ItemsAsync(session, null)).Keys)).IsEqualTo("orders,orders_11,orders_v1,orders_main");
        await Assert.That(async () => await RowsAsync(session, FileViews.At(relation, new(null, "gone")))).Throws<InvalidOperationException>();

        var early = DateTimeOffset.FromUnixTimeMilliseconds(LakeTables.Start + 1);
        await Assert.That(await FileViews.FindAsync(relation.Origin, early, CancellationToken.None)).IsEqualTo(new(LakeTables.First));
        await Assert.That(await FileViews.FindAsync(relation.Origin, early.AddDays(-1), CancellationToken.None)).IsNull();

        session.Remove(new(CatalogKind.Table, "orders_v1"));
        await Assert.That((await SessionReader.ItemsAsync(session, null)).ContainsKey("orders_v1")).IsFalse();
        session.Remove(table);
        await Assert.That((await SessionReader.ItemsAsync(session, null)).ContainsKey(Orders)).IsTrue();
    }

    /// <summary>Snapshots, references and files of an Iceberg table are listed, and the snapshots can be opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesIceberg()
    {
        using var directory = new TemporaryDirectory();
        await LakeTables.WriteIcebergAsync(directory.File(Orders));
        await using var session = await FileSession.OpenAsync(directory.File(Orders), CancellationToken.None);
        var relation = session.Find((await SessionReader.ItemsAsync(session, null))[Orders])!;
        var report = await FileReports.ReadAsync(relation, session.Folder, CancellationToken.None);
        await Assert.That(ReportText.Titles(report)).IsEqualTo("Overview,Snapshots,Branches and tags,Files,Schema,History,Settings");
        await Assert.That(ReportText.Column(report, "Snapshots", "Snapshot")).IsEqualTo("22,11");

        // Files with deletions make the number of rows of the current snapshot unknown.
        await Assert.That(ReportText.Column(report, "Snapshots", "Rows")).IsEqualTo(",5");
        await Assert.That(relation.Rows).IsNull();
        await Assert.That(report.All[1].Points[1]).IsEqualTo(new(LakeTables.First));
        await Assert.That(ReportText.Column(report, "Branches and tags", "Name")).IsEqualTo("main,v1");
        await Assert.That(ReportText.Column(report, "Schema", "Type")).IsEqualTo("int,string");
        await Assert.That(ReportText.Column(report, "Settings", "Value")).IsEqualTo("tests");
        var files = await ReportText.LoadAsync(report, "Files");
        await Assert.That(ReportText.Column(files, "Contents")).IsEqualTo("Rows,Positions of deleted rows,Values of deleted rows");
    }

    /// <summary>Every version of a Delta table can be opened, and its files and partitions are listed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsDeltaVersions()
    {
        using var directory = new TemporaryDirectory();
        await LakeTables.WriteDeltaAsync(directory.File(Orders));
        await using var session = await FileSession.OpenAsync(directory.File(Orders), CancellationToken.None);
        var table = (await SessionReader.ItemsAsync(session, null))[Orders];
        await Assert.That(await SessionReader.TextAsync(session, $"SELECT id, region FROM {Orders}")).IsEqualTo("2|s");
        var relation = session.Find(table)!;
        var middle = FileViews.At(relation, new(1));
        await Assert.That(middle.Detail).IsEqualTo("Delta Lake · version 1");
        var item = session.Add(middle);
        await Assert.That(await SessionReader.TextAsync(session, "SELECT id, region FROM orders_v1 ORDER BY id")).IsEqualTo("1|n;2|s");
        var time = DateTimeOffset.FromUnixTimeMilliseconds(LakeTables.Start + LakeTables.Day);
        await Assert.That(await FileViews.FindAsync(relation.Origin, time, CancellationToken.None)).IsEqualTo(new(1));

        var report = await FileReports.ReadAsync(session.Find(item)!, session.Folder, CancellationToken.None);
        await Assert.That(ReportText.Titles(report)).IsEqualTo("Overview,Versions,Files,Partitions,Schema,Settings");
        await Assert.That(ReportText.Column(report, "Versions", "Version")).IsEqualTo("2,1,0");
        await Assert.That(ReportText.Column(report, "Files", "File")).IsEqualTo("region=n/a.parquet,region=s/b.parquet");
        await Assert.That(ReportText.Column(report, "Partitions", "Partition")).IsEqualTo("region=n,region=s");
        await Assert.That(ReportText.Fact(report, "Rows")).IsEqualTo("2");
        await Assert.That(ReportText.Fact(report, "Version shown")).IsEqualTo("1");
    }

    /// <summary>A table whose first log files were removed after a checkpoint tells why it cannot be read, instead of showing a part of its files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsIncompleteDeltaLogs()
    {
        const string first = "_delta_log/00000000000000000000.json";
        using var directory = new TemporaryDirectory();
        await LakeTables.WriteDeltaAsync(directory.File(Orders));
        File.Delete(Path.Combine(directory.File(Orders), first));
        await using var session = await FileSession.OpenAsync(directory.File(Orders), CancellationToken.None);
        var table = (await SessionReader.ItemsAsync(session, null))[Orders];
        var relation = session.Find(table)!;
        await Assert.That(() => FileReports.ReadAsync(relation, session.Folder, CancellationToken.None)).Throws<NotSupportedException>().WithMessageContaining("were removed");
        await Assert.That(async () => await SessionReader.TextAsync(session, session.SelectSql(table))).Throws<NotSupportedException>().WithMessageContaining("were removed");
    }

    /// <summary>A line of the log that is not JSON is reported as damage.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsDamagedDeltaLogs()
    {
        using var directory = new TemporaryDirectory();
        await LakeTables.WriteDeltaAsync(directory.File(Orders));
        await File.AppendAllTextAsync(Path.Combine(directory.File(Orders), "_delta_log", "00000000000000000001.json"), "{\"add\":");
        await using var session = await FileSession.OpenAsync(directory.File(Orders), CancellationToken.None);
        var relation = session.Find((await SessionReader.ItemsAsync(session, null))[Orders])!;
        await Assert.That(() => FileReports.ReadAsync(relation, session.Folder, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Fields inside lists and maps are part of the schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsNestedDeltaFields()
    {
        const string schema = """
            {\"type\":\"struct\",\"fields\":[{\"name\":\"id\",\"type\":\"long\",\"nullable\":false,\"metadata\":{}},
            {\"name\":\"lines\",\"type\":{\"type\":\"array\",\"elementType\":{\"type\":\"struct\",\"fields\":[{\"name\":\"price\",\"type\":\"double\",\"nullable\":true,\"metadata\":{}}]},
            \"containsNull\":true},\"nullable\":true,\"metadata\":{}},
            {\"name\":\"tags\",\"type\":{\"type\":\"map\",\"keyType\":\"string\",\"valueType\":\"integer\",\"valueContainsNull\":true},\"nullable\":true,\"metadata\":{}}]}
            """;
        using var directory = new TemporaryDirectory();
        var log = Directory.CreateDirectory(directory.File("_delta_log")).FullName;
        var text = schema.ReplaceLineEndings(string.Empty);
        var metadata = $$$$"""{"metaData":{"id":"x","format":{"provider":"parquet","options":{}},"schemaString":"{{{{text}}}}","partitionColumns":[],"configuration":{}}}""";
        await File.WriteAllTextAsync(Path.Combine(log, "00000000000000000000.json"), $"{{\"protocol\":{{\"minReaderVersion\":1,\"minWriterVersion\":2}}}}\n{metadata}\n");
        var history = await DeltaLog.ReadAsync(directory.Path, null, CancellationToken.None);
        await Assert.That(string.Join(',', history.Schema.ConvertAll(static field => $"{string.Join('.', field.Path)}:{field.Type}")))
            .IsEqualTo("id:long,lines:array,lines.element:struct,lines.element.price:double,tags:map,tags.key:string,tags.value:integer");
    }

    /// <summary>Adds an entry and reads its rows.</summary>
    /// <param name="session">Session.</param>
    /// <param name="relation">Entry.</param>
    /// <returns>Rows as text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<string> RowsAsync(FileSession session, FileRelation relation) => SessionReader.TextAsync(session, session.SelectSql(session.Add(relation)));
}
