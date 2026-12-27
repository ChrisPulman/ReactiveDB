// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the Parquet metadata functions over granted local files.</summary>
public sealed class FileParquetMetadataTests
{
    /// <summary>First fixture file.</summary>
    private const string FirstFile = "a.parquet";

    /// <summary>First identifier of the second fixture file.</summary>
    private const int SecondStart = 10;

    /// <summary>File metadata function.</summary>
    private const string FileMetadata = "parquet_file_metadata";

    /// <summary>Column chunk metadata function.</summary>
    private const string ColumnMetadata = "parquet_metadata";

    /// <summary>Schema function.</summary>
    private const string Schema = "parquet_schema";

    /// <summary>Key-value metadata function.</summary>
    private const string KeyValues = "parquet_kv_metadata";

    /// <summary>A file with unreadable pages and a valid footer returns the same metadata as the intact file.</summary>
    /// <param name="function">Metadata function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(FileMetadata)]
    [Arguments(ColumnMetadata)]
    [Arguments(Schema)]
    [Arguments(KeyValues)]
    public async Task CorruptPagesAreNotDecoded(string function)
    {
        using var root = new TransferRoot();
        var path = root.Combine(FirstFile);
        var content = await ParquetMetadataFiles.WriteAsync(path, 1);
        var sql = $"SELECT * FROM {function}('a.parquet')";
        var expected = await ParquetMetadataFiles.LinesAsync(root.Database, sql);
        await Assert.That(expected).IsNotEmpty();
        await File.WriteAllBytesAsync(path, ParquetMetadataFiles.CorruptPages(content));
        await Assert.That(async () => await ParquetMetadataFiles.LinesAsync(root.Database, "SELECT * FROM read_parquet('a.parquet')")).Throws<FormatException>();
        await Assert.That(await ParquetMetadataFiles.LinesAsync(root.Database, sql)).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>No read request overlaps the page region of the file.</summary>
    /// <param name="function">Metadata function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(FileMetadata)]
    [Arguments(ColumnMetadata)]
    [Arguments(Schema)]
    [Arguments(KeyValues)]
    public async Task PageBytesAreNotRequested(string function)
    {
        using var root = new TransferRoot();
        var content = await ParquetMetadataFiles.WriteAsync(root.Combine(FirstFile), 1);
        await using var guarded = new ParquetDeniedChunkStream(content, ParquetMetadataFiles.PageStart, ParquetMetadataFiles.FooterStart(content) - ParquetMetadataFiles.PageStart);
        await Assert.That(await SqlFileParquetMetadata.ReadAsync(guarded, function, FirstFile, CancellationToken.None)).IsNotEmpty();
        guarded.Position = 0;
        await Assert.That(async () => await guarded.QueryParquetAsync("SELECT * FROM read_parquet('input')", CancellationToken.None).ToArrayAsync()).Throws<IOException>();
    }

    /// <summary>Returns the counts of each matching file in name order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesFiles()
    {
        using var root = await FixtureAsync();
        string[] expected = ["'a.parquet';3;2;3", "'sub/b.parquet';3;2;3"];
        await CheckAsync(root, "SELECT file_name, num_rows, num_row_groups, num_columns FROM parquet_file_metadata('**/*.parquet')", expected);
        await CheckAsync(root, "SELECT SUM(m.num_rows) AS n FROM PARQUET_FILE_METADATA(['a.parquet', 'a.parquet']) AS m", ["6"]);
    }

    /// <summary>Returns typed column statistics, with null for each statistic that the file does not store.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesColumns()
    {
        using var root = await FixtureAsync();
        const string columns = "row_group_id, column_id, path_in_schema, num_values, stats_null_count, stats_distinct_count, "
            + "stats_min_value, stats_max_value, stats_min_value_raw, stats_min_raw, min_is_exact";
        string[] expected =
        [
            "0;0;'id';2;1;null;'1';'1';x01000000;null;True",
            "0;1;'reading';2;null;null;null;null;null;null;null",
            "0;2;'tags, list, element';2;null;null;null;null;null;null;null",
            "1;0;'id';1;0;null;'2';'2';x02000000;null;True",
        ];
        await CheckAsync(root, $"SELECT {columns} FROM parquet_metadata('a.parquet') LIMIT 4", expected);
        await CheckAsync(root, "SELECT MAX(CAST(stats_max_value AS INTEGER)) AS top FROM parquet_metadata('**/*.parquet') WHERE path_in_schema = 'id'", ["11"]);
        await CheckAsync(root, "SELECT COUNT(*) AS n FROM parquet_metadata('a.parquet') WHERE stats_min_value_raw = '\\x01\\x00\\x00\\x00'::BLOB", ["1"]);
    }

    /// <summary>Returns the schema tree with exact field paths.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesSchema()
    {
        using var root = await FixtureAsync();
        string[] expected = ["1;'id';'INT32';'INTEGER';[id]", "2;'reading';'DOUBLE';'DOUBLE';[reading]", "5;'element';'BYTE_ARRAY';'VARCHAR';[tags,list,element]"];
        await CheckAsync(root, "SELECT column_id, name, type, sql_type, field_path FROM parquet_schema('a.parquet') WHERE type IS NOT NULL", expected);
        await CheckAsync(root, "SELECT field_path[1] AS head, len(field_path) AS n FROM parquet_schema('a.parquet') WHERE name = 'element'", ["'tags';3"]);
    }

    /// <summary>Repeated keys keep their order, and a missing value differs from an empty one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateKeysKeepOrder()
    {
        using var root = await FixtureAsync();
        string[] expected = ["'a.parquet';x6B;x00FF;0", "'a.parquet';x6B;null;1", "'a.parquet';x61;x;2", "'a.parquet';x6B;x01;3"];
        await CheckAsync(root, "SELECT * FROM parquet_kv_metadata('a.parquet')", expected);
        await CheckAsync(root, "SELECT * FROM parquet_kv_metadata('a.parquet') ORDER BY ordinal", expected);
        await CheckAsync(root, "SELECT ordinal FROM parquet_kv_metadata('a.parquet') WHERE key = 'k'::BLOB ORDER BY ordinal DESC", ["3", "1", "0"]);
    }

    /// <summary>A file without rows has a count of zero and still describes each declared field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyFileKeepsSchema()
    {
        using var root = new TransferRoot();
        await using (var stream = File.Create(root.Combine("empty.parquet")))
        {
            var schema = new Dictionary<string, Type> { ["id"] = typeof(long), ["name"] = typeof(string) };
            _ = await Parquet.WriteAsync(AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>(), schema, stream, CancellationToken.None);
        }

        await CheckAsync(root, "SELECT count(*) AS n FROM read_parquet('empty.parquet')", ["0"]);
        await CheckAsync(root, "SELECT name, sql_type FROM parquet_schema('empty.parquet') WHERE column_id > 0", ["'id';'BIGINT'", "'name';'VARCHAR'"]);
        await CheckAsync(root, "SELECT num_rows, num_columns FROM parquet_file_metadata('empty.parquet')", ["0;2"]);
        await CheckAsync(root, "SELECT * FROM parquet_metadata('empty.parquet')", []);
        await CheckAsync(root, "SELECT * FROM parquet_kv_metadata('empty.parquet')", []);
    }

    /// <summary>Column types do not depend on the content of the file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnTypesAreFixed()
    {
        using var root = await FixtureAsync();
        const string sql = "SELECT typeof(stats_min_value) AS a, typeof(stats_min_raw) AS b, "
            + "typeof(stats_distinct_count) AS c, typeof(max_is_exact) AS d FROM parquet_metadata('a.parquet') LIMIT 1";
        await CheckAsync(root, sql, ["'VARCHAR';'BLOB';'BIGINT';'BOOLEAN'"]);
        await CheckAsync(root, "SELECT typeof(field_path) AS a FROM parquet_schema('a.parquet') LIMIT 1", ["'VARCHAR[]'"]);
    }

    /// <summary>Binary bounds are escaped, and text bounds are kept.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FormatsBinaryBounds()
    {
        using var root = new TransferRoot();
        await File.WriteAllBytesAsync(root.Combine("binary.parquet"), ParquetStatisticsSqlTests.BinaryBounds([0, (byte)'a'], text: false));
        await File.WriteAllBytesAsync(root.Combine("text.parquet"), ParquetStatisticsSqlTests.BinaryBounds("hello"u8.ToArray(), text: true));
        await CheckAsync(root, "SELECT stats_min_value, stats_min_value_raw FROM parquet_metadata(['binary.parquet', 'text.parquet'])", ["'\\x00a';x0061", "'hello';x68656C6C6F"]);
    }

    /// <summary>Metadata relations join with file data, with catalog tables and inside common table expressions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JoinsOtherSources()
    {
        using var root = await FixtureAsync();
        _ = await root.ExecuteAsync("CREATE TABLE expected (name VARCHAR, sql_type VARCHAR)");
        _ = await root.ExecuteAsync("INSERT INTO expected VALUES ('id', 'BIGINT'), ('reading', 'DOUBLE')");
        await CheckAsync(root, "SELECT s.name FROM parquet_schema('a.parquet') s JOIN expected e ON s.name = e.name WHERE s.sql_type <> e.sql_type", ["'id'"]);
        const string counts = "WITH f AS (SELECT file_name, num_rows FROM parquet_file_metadata('a.parquet')) "
            + "SELECT f.num_rows, COUNT(*) AS n FROM f CROSS JOIN read_parquet('a.parquet') p GROUP BY f.num_rows";
        await CheckAsync(root, counts, ["3;3"]);
    }

    /// <summary>A path outside the granted directory is refused, also in a list, through a link and in a pattern.</summary>
    /// <param name="function">Metadata function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(FileMetadata)]
    [Arguments(ColumnMetadata)]
    [Arguments(Schema)]
    [Arguments(KeyValues)]
    public async Task PathsStayInsideRoot(string function)
    {
        using var root = await FixtureAsync();
        using var outside = await FixtureAsync();
        var external = outside.Combine(FirstFile).Replace('\\', '/');
        var parent = $"../{Path.GetFileName(outside.Path)}/{FirstFile}";
        _ = Directory.CreateSymbolicLink(root.Combine("linked"), outside.Path);
        foreach (var path in new[] { $"'{external}'", $"'{parent}'", $"['a.parquet', '{parent}']", "'linked/a.parquet'", "'linked/*.parquet'" })
        {
            await Assert.That(async () => await ParquetMetadataFiles.LinesAsync(root.Database, $"SELECT * FROM {function}({path})")).Throws<UnauthorizedAccessException>();
        }

        await Assert.That(async () => await ParquetMetadataFiles.LinesAsync(root.Database, $"SELECT * FROM {function}('https://host/a.parquet')")).Throws<NotSupportedException>();
        var ungranted = new Database();
        await Assert.That(async () => await ParquetMetadataFiles.LinesAsync(ungranted, $"SELECT * FROM {function}('a.parquet')")).Throws<UnauthorizedAccessException>();
    }

    /// <summary>Reader options, wrong arguments and missing files fail.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidCalls()
    {
        using var root = await FixtureAsync();
        foreach (var arguments in new[] { "'a.parquet', filename=true", "'a.parquet', hive_partitioning=true", "'a.parquet', union_by_name=true", string.Empty, "1" })
        {
            await Assert.That(async () => await ParquetMetadataFiles.LinesAsync(root.Database, $"SELECT * FROM parquet_schema({arguments})")).Throws<FormatException>();
        }

        await Assert.That(async () => await ParquetMetadataFiles.LinesAsync(root.Database, "SELECT * FROM parquet_schema('absent.parquet')")).Throws<FileNotFoundException>();
        await Assert.That(async () => await ParquetMetadataFiles.LinesAsync(root.Database, "SELECT absent FROM parquet_schema('a.parquet')")).Throws<ArgumentException>();
        const string ordinary = "SELECT * FROM parquet_schema('a.parquet')";
        var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await root.Database.Current.QuerySql(ordinary, CancellationToken.None).ToArrayAsync());
        await Assert.That(error!.Message).Contains("QueryFilesSqlAsync");
    }

    /// <summary>Damaged footers and mismatched magic markers fail for each function.</summary>
    /// <param name="function">Metadata function.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(FileMetadata)]
    [Arguments(ColumnMetadata)]
    [Arguments(Schema)]
    [Arguments(KeyValues)]
    public async Task RejectsInvalidFooters(string function)
    {
        using var root = await FixtureAsync();
        var path = root.Combine(FirstFile);
        var content = await File.ReadAllBytesAsync(path);
        var sql = $"SELECT * FROM {function}('a.parquet')";
        var damaged = (byte[])content.Clone();
        damaged.AsSpan(ParquetMetadataFiles.FooterStart(content), ParquetMetadataFiles.PageStart).Fill(byte.MaxValue);
        foreach (var invalid in new[] { damaged, content[..^1], [] })
        {
            await File.WriteAllBytesAsync(path, invalid);
            await Assert.That(async () => await ParquetMetadataFiles.LinesAsync(root.Database, sql)).Throws<FormatException>();
        }

        "PARE"u8.CopyTo(content.AsSpan(content.Length - ParquetMetadataFiles.PageStart));
        await File.WriteAllBytesAsync(path, content);
        await Assert.That(async () => await ParquetMetadataFiles.LinesAsync(root.Database, sql)).Throws<FormatException>();
    }

    /// <summary>No handle stays open between rows, and cancellation stops before the next file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReleasesFilesAndObservesCancellation()
    {
        using var root = await FixtureAsync();
        using var statement = new CancellationTokenSource();
        const string sql = "SELECT file_name FROM parquet_file_metadata('**/*.parquet')";
        await using (var cursor = root.Database.QueryFilesSqlAsync(sql, statement.Token).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await using (var exclusive = new FileStream(root.Combine(FirstFile), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                await Assert.That(exclusive.CanWrite).IsTrue();
            }

            await statement.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, statement.Token).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>A bound relation can be read again with another token.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplaysWithSeparateTokens()
    {
        using var root = await FixtureAsync();
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var scan = new SqlFileScan(SqlFileAccess.Grant(root.Path)!, KeyValues, SqlFileOptions.Parse("'a.parquet'", false), FileQueryOptions.Default);
        var data = await scan.BindAsync(statement.Token);
        const int entries = 4;
        foreach (var token in new[] { consumer.Token, statement.Token, CancellationToken.None })
        {
            await using (var cursor = data.Rows.GetAsyncEnumerator(token))
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            }

            await Assert.That((await data.Rows.ToArrayAsync(token)).Length).IsEqualTo(entries);
        }
    }

    /// <summary>Checks formatted rows in order.</summary>
    /// <param name="root">Granted directory.</param>
    /// <param name="sql">Query.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>Check completion.</returns>
    private static async Task CheckAsync(TransferRoot root, string sql, string[] expected) =>
        await Assert.That(await ParquetMetadataFiles.LinesAsync(root.Database, sql)).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);

    /// <summary>Creates one file in the root and another in a subdirectory.</summary>
    /// <returns>Owned directory.</returns>
    private static async Task<TransferRoot> FixtureAsync()
    {
        var root = new TransferRoot();
        _ = await ParquetMetadataFiles.WriteAsync(root.Combine(FirstFile), 1);
        _ = Directory.CreateDirectory(root.Combine("sub"));
        _ = await ParquetMetadataFiles.WriteAsync(root.Combine("sub/b.parquet"), SecondStart);
        return root;
    }
}
