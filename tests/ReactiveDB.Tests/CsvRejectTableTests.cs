// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the rows of the CSV reject tables.</summary>
public sealed class CsvRejectTableTests
{
    /// <summary>Reader options that store the rejects of declared columns.</summary>
    private const string Options = "columns={'id':'INTEGER','v':'BOOLEAN'}, ignore_errors=true, store_rejects=true";

    /// <summary>First file.</summary>
    private const string First = "a.csv";

    /// <summary>Second file.</summary>
    private const string Second = "b.csv";

    /// <summary>Complete rows of the reject table.</summary>
    private static readonly string[] Expected =
    [
        "query_id=Int64:1;scan_id=Int64:1;file=String:a.csv;record_number=Int64:3;field_number=Int32:1;"
            + "column_name=String:id;column_type=String:INTEGER;error_code=String:CSV_CONVERSION;error_type=String:Conversion;",
        "query_id=Int64:1;scan_id=Int64:1;file=String:a.csv;record_number=Int64:4;field_number=Int32:2;"
            + "column_name=String:v;column_type=String:BOOLEAN;error_code=String:CSV_TOO_FEW_FIELDS;error_type=String:TooFewFields;",
        "query_id=Int64:1;scan_id=Int64:1;file=String:a.csv;record_number=Int64:5;field_number=Int32:3;"
            + "column_name=null;column_type=null;error_code=String:CSV_TOO_MANY_FIELDS;error_type=String:TooManyFields;",
        "query_id=Int64:1;scan_id=Int64:2;file=String:b.csv;record_number=Int64:2;field_number=Int32:2;"
            + "column_name=String:v;column_type=String:BOOLEAN;error_code=String:CSV_CONVERSION;error_type=String:Conversion;",
    ];

    /// <summary>Each skipped record gives its file, position, column and code, and the callback still receives it.</summary>
    /// <param name="function">CSV table function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv")]
    [Arguments("read_csv_auto")]
    public async Task ListsEveryReject(string function)
    {
        const int byteLimit = 1024;
        const int expectedRows = 2;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(First), "id,v\n1,true\nx,true\n2\n3,true,z\n");
        await File.WriteAllTextAsync(root.Combine(Second), "id,v\n4,no\n5,true\n");
        var reports = new List<string>();
        var options = new FileQueryOptions(byteLimit) { CsvRejected = (path, reject) => reports.Add($"{path}:{reject.RecordNumber}:{reject.FieldNumber}:{reject.Reason}") };
        var rows = await root.Database.QueryFilesSqlAsync($"SELECT id FROM {function}(['a.csv','b.csv'], {Options})", options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(string.Join('|', reports)).IsEqualTo("a.csv:3:1:Conversion|a.csv:4:2:TooFewFields|a.csv:5:3:TooManyFields|b.csv:2:2:Conversion");
        await Assert.That(await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM reactivedb_rejects()")).IsEquivalentTo(Expected);
    }

    /// <summary>The scan table has one row for each file with rejects and the settings that detection found.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesEachFile()
    {
        const int accepted = 3;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(First), "# note\nid;v\n1;a\n2\n");
        await File.WriteAllTextAsync(root.Combine("clean.csv"), "id;v\n3;c\n");
        await File.WriteAllTextAsync(root.Combine("z.csv"), "id|v\n4|\"d\\\"\"\n5\n6\n");
        const string sql = "SELECT id FROM read_csv(['a.csv','clean.csv','z.csv'], auto_detect=true, comment='#', nullstr='NA', ignore_errors=true, store_rejects=true, rejects_limit=1)";
        await Assert.That(await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).CountAsync()).IsEqualTo(accepted);
        var rows = await TransferRoot.RowsAsync(
            root.Database.Current,
            "SELECT query_id, scan_id, file, delimiter, quote, escape, comment, null_string, header, skip, rejected_records, stored_rejects FROM reactivedb_reject_scans()");
        const string common = "comment=String:#;null_string=String:NA;header=Boolean:True;skip=Int32:0;";
        await Assert.That(string.Join('|', rows)).IsEqualTo(
            $"query_id=Int64:1;scan_id=Int64:1;file=String:a.csv;delimiter=String:;;quote=String:\";escape=String:\";{common}rejected_records=Int64:1;stored_rejects=Int32:1;|"
            + $"query_id=Int64:1;scan_id=Int64:3;file=String:z.csv;delimiter=String:|;quote=String:\";escape=String:\\;{common}rejected_records=Int64:2;stored_rejects=Int32:1;");
        var columns = await TransferRoot.RowsAsync(
            root.Database.Current,
            "SELECT array_to_string(column_names, ',') AS n, array_to_string(column_types, ',') AS t FROM reactivedb_reject_scans() WHERE file = 'a.csv'");
        await Assert.That(columns[0]).IsEqualTo("n=String:id,v;t=String:BIGINT,VARCHAR;");
    }

    /// <summary>The tables join with each other and with aggregates like other relations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinsRejectsWithScans()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(CsvOptionFile.Name), "id,v\nx,true\ny,true\n");
        _ = await CsvOptionFile.QueryAsync(root, $"SELECT * FROM read_csv('{CsvOptionFile.Name}', {Options})");
        var rows = await TransferRoot.RowsAsync(
            root.Database.Current,
            "SELECT s.file, COUNT(*) AS n FROM reactivedb_reject_scans() s JOIN reactivedb_rejects() r ON r.scan_id = s.scan_id GROUP BY s.file");
        await Assert.That(string.Join('|', rows)).IsEqualTo("file=String:data.csv;n=Int64:2;");
        await Assert.That(async () => await TransferRoot.RowsAsync(root.Database.Current, "SELECT missing FROM reactivedb_rejects()")).Throws<ArgumentException>();
        await Assert.That(async () => await TransferRoot.RowsAsync(root.Database.Current, "SELECT * FROM reactivedb_rejects(1)")).Throws<FormatException>();
    }

    /// <summary>Two sources of one query share its number, and a source without the option stores nothing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SourcesShareTheQuery()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine(First), "id,v\n1,true\nx,true\n");
        await File.WriteAllTextAsync(root.Combine(Second), "id,v\n1,true\ny,true\n");
        const string plain = "columns={'id':'INTEGER','v':'BOOLEAN'}, ignore_errors=true, store_rejects=false";
        _ = await CsvOptionFile.QueryAsync(root, $"SELECT a.id FROM read_csv('a.csv', {Options}) a JOIN read_csv('b.csv', {Options}) b ON a.id = b.id");
        _ = await CsvOptionFile.QueryAsync(root, $"SELECT a.id FROM read_csv('a.csv', {plain}) a JOIN read_csv('b.csv', {Options}) b ON a.id = b.id");
        var rows = await TransferRoot.RowsAsync(root.Database.Current, "SELECT query_id AS q, file AS f FROM reactivedb_rejects() ORDER BY query_id, file");
        await Assert.That(string.Join('|', rows)).IsEqualTo("q=Int64:1;f=String:a.csv;|q=Int64:1;f=String:b.csv;|q=Int64:2;f=String:b.csv;");
    }
}
