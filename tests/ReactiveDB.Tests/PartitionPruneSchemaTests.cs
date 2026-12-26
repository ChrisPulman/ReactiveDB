// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks partition types, reader formats and the schemas of skipped files.</summary>
public sealed class PartitionPruneSchemaTests
{
    /// <summary>Partition options with an integer year.</summary>
    private const string Typed = "hive_partitioning=true, hive_types={'year':'INTEGER'}";

    /// <summary>File of the skipped year.</summary>
    private const string Old = "log/year=2025/a.csv";

    /// <summary>File of the selected year.</summary>
    private const string New = "log/year=2026/b.csv";

    /// <summary>Result of the selected year.</summary>
    private const string Selected = "id=2";

    /// <summary>Identifier in the selected file.</summary>
    private const int SelectedId = 2;

    /// <summary>Content of the selected file.</summary>
    private const string Content = "id\n2\n";

    /// <summary>Every table reader leaves the other year closed, and reports it when the year is selected.</summary>
    /// <param name="reader">Reader function.</param>
    /// <param name="extension">File extension.</param>
    /// <param name="first">Content of the skipped year.</param>
    /// <param name="second">Content of the selected year.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv", "csv", "id\n1\n", Content)]
    [Arguments("read_json", "json", "[{\"id\":1}]", "[{\"id\":2}]")]
    [Arguments("read_ndjson", "ndjson", "{\"id\":1}\n", "{\"id\":2}\n")]
    public async Task TextReaders(string reader, string extension, string first, string second)
    {
        using var files = await PartitionedFiles.CreateAsync();
        var old = await files.WriteAsync($"log/year=2025/a.{extension}", first);
        _ = await files.WriteAsync($"log/year=2026/b.{extension}", second);
        await CheckAsync(files, old, $"SELECT id FROM {reader}('log/**/*.{extension}', {Typed})");
    }

    /// <summary>Parquet files of another year stay closed while row-group elimination remains active.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParquetReader()
    {
        using var files = await PartitionedFiles.CreateAsync();
        var old = files.PathOf("log/year=2025/a.parquet");
        await WriteParquetAsync(old, 1);
        await WriteParquetAsync(files.PathOf("log/year=2026/b.parquet"), SelectedId);
        await CheckAsync(files, old, $"SELECT id FROM read_parquet('log/**/*.parquet', {Typed})");
    }

    /// <summary>Text partitions compare as text when no type is declared.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UntypedPartitions()
    {
        using var files = await PartitionedFiles.CreateAsync();
        await using var denied = PartitionedFiles.Deny(await files.WriteAsync(Old, Content));
        _ = await files.WriteAsync(New, Content);
        var rows = await files.QueryAsync("SELECT id, year FROM read_csv('log/**/*.csv', hive_partitioning=true) WHERE year = '2026'");
        await Assert.That(rows).IsEquivalentTo(["id=2;year=2026"]);
    }

    /// <summary>Applies declared types to values, keeps nulls and orders numerically.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredTypes()
    {
        using var files = await PartitionedFiles.CreateAsync();
        _ = await files.WriteAsync("log/n=9/day=2026-01-02/a.csv", Content);
        _ = await files.WriteAsync("log/n=10/day=__HIVE_DEFAULT_PARTITION__/a.csv", Content);
        const string sql = "SELECT n, day FROM read_csv('log/**/*.csv', hive_partitioning=true, hive_types={'N':'INTEGER','day':'DATE'}) ORDER BY n";
        var rows = await files.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync();
        const int small = 9;
        await Assert.That(rows[0]["n"]).IsEqualTo(small);
        await Assert.That(rows[0]["day"]).IsEqualTo(DateOnly.ParseExact("2026-01-02", "O"));
        await Assert.That(rows[1]["day"]).IsNull();
    }

    /// <summary>Rejects type options that do not apply to the input.</summary>
    /// <param name="source">Reader call.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("read_csv('log/**/*.csv', hive_types={'year':'INTEGER'})")]
    [Arguments("read_csv('log/**/*.csv', hive_partitioning=true, hive_types={'month':'INTEGER'})")]
    [Arguments("read_csv('log/**/*.csv', hive_partitioning=true, hive_types={'year':'TINYINT'})")]
    [Arguments("read_csv('log/**/*.csv', hive_partitioning=true, hive_types={'year':'DATE'})")]
    [Arguments("read_csv('log/**/*.csv', hive_partitioning=true, hive_types={'year':'INTEGER','YEAR':'BIGINT'})")]
    [Arguments("read_csv('log/**/*.csv', hive_partitioning=true, hive_types={})")]
    [Arguments("glob('log/**/*.csv', hive_types={'year':'INTEGER'})")]
    public async Task InvalidTypes(string source)
    {
        using var files = await PartitionedFiles.CreateAsync();
        _ = await files.WriteAsync(New, Content);
        await Assert.That(async () => await files.QueryAsync($"SELECT * FROM {source}")).Throws<FormatException>();
    }

    /// <summary>A constant is not a reference to a file column with the same text, in the filter or in the scan.</summary>
    /// <param name="condition">WHERE clause.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("year = 2026")]
    [Arguments("CAST(year AS VARCHAR) = '2026'")]
    [Arguments("year = 2026 AND id > 0")]
    public async Task ColumnNamedLikeConstant(string condition)
    {
        using var files = await PartitionedFiles.CreateAsync();
        const string header = "id,2026,'2026'\n";
        _ = await files.WriteAsync(Old, $"{header}1,2025,2025\n");
        _ = await files.WriteAsync(New, $"{header}2,5,5\n");
        await Assert.That(await files.QueryAsync($"SELECT id FROM read_csv('log/**/*.csv', {Typed}) WHERE {condition}")).IsEquivalentTo([Selected]);
        await Assert.That(await files.QueryAsync($"SELECT id FROM read_csv('log/**/*.csv', {Typed}) WHERE \"2026\" = 5")).IsEquivalentTo([Selected]);
    }

    /// <summary>A skipped file is not checked for its physical columns, but a scan of it still fails.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkippedColumnsAreNotChecked()
    {
        using var files = await PartitionedFiles.CreateAsync();
        _ = await files.WriteAsync(Old, "other,id\nx,1\n");
        _ = await files.WriteAsync(New, Content);
        const string sql = $"SELECT id FROM read_csv('log/**/*.csv', {Typed})";
        await Assert.That(await files.QueryAsync($"{sql} WHERE year = 2026")).IsEquivalentTo([Selected]);
        await Assert.That(async () => await files.QueryAsync(sql)).Throws<FormatException>();
    }

    /// <summary>Partition names come from the path, so a difference is reported without opening the skipped file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SkippedPartitionNamesAreChecked()
    {
        using var files = await PartitionedFiles.CreateAsync();
        await using var denied = PartitionedFiles.Deny(await files.WriteAsync("log/year=2025/month=1/a.csv", Content));
        _ = await files.WriteAsync(New, Content);
        await Assert.That(async () => await files.QueryAsync($"SELECT id FROM read_csv('log/**/*.csv', {Typed}) WHERE year = 2026")).Throws<FormatException>();
    }

    /// <summary>A union reads the columns of every file but no rows of a skipped file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnionKeepsSkippedColumns()
    {
        using var files = await PartitionedFiles.CreateAsync();
        _ = await files.WriteAsync(Old, "id,extra\n1,2\nbad\n");
        _ = await files.WriteAsync(New, Content);
        const string sql = $"SELECT * FROM read_csv('log/**/*.csv', {Typed}, union_by_name=true, sample_size=1)";
        await Assert.That(await files.QueryAsync($"{sql} WHERE year = 2026")).IsEquivalentTo(["id=2;extra=null;year=2026"]);
        await Assert.That(async () => await files.QueryAsync(sql)).Throws<FormatException>();
    }

    /// <summary>A name that is a partition in one file and a stored column in another never skips a file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedPartitionAndStoredColumn()
    {
        using var files = await PartitionedFiles.CreateAsync();
        _ = await files.WriteAsync("log/plain/a.csv", "id,year\n1,2026\n3,2025\n");
        _ = await files.WriteAsync(New, Content);
        var rows = await files.QueryAsync($"SELECT id FROM read_csv('log/**/*.csv', {Typed}, union_by_name=true) WHERE year = 2026");
        await Assert.That(rows).IsEquivalentTo(["id=1", Selected]);
    }

    /// <summary>Runs one reader with the skipped year denied, then selects the denied year.</summary>
    /// <param name="files">Fixture.</param>
    /// <param name="old">Denied file.</param>
    /// <param name="sql">Unfiltered query.</param>
    /// <returns>Check completion.</returns>
    private static async Task CheckAsync(PartitionedFiles files, string old, string sql)
    {
        await using var denied = PartitionedFiles.Deny(old);
        await Assert.That(await files.QueryAsync($"{sql} WHERE year = 2026")).IsEquivalentTo([Selected]);
        await Assert.That(await files.QueryAsync($"{sql} WHERE year = 2026 AND id = 2")).IsEquivalentTo([Selected]);
        await Assert.That(async () => await files.QueryAsync(sql)).Throws<IOException>();
        await Assert.That(async () => await files.QueryAsync($"{sql} WHERE year = 2025")).Throws<IOException>();
    }

    /// <summary>Writes a single integer row.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="id">Value.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteParquetAsync(string path, int id)
    {
        await using var stream = File.Create(path);
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { ["id"] = id }];
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), new Dictionary<string, Type> { ["id"] = typeof(int) }, stream, new ParquetWriteOptions(), CancellationToken.None);
    }
}
