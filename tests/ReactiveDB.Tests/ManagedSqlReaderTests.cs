// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Dedicated SQL evidence for explicit managed-format registrations and grant enforcement.</summary>
public sealed class ManagedSqlReaderTests
{
    /// <summary>Fixture SQL type.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Fixture record count.</summary>
    private const int FixtureRows = 2;

    /// <summary>Avro SQL function.</summary>
    private const string AvroFunction = "read_avro";

    /// <summary>Iceberg metadata input.</summary>
    private const string MetadataPath = "metadata.json";

    /// <summary>Scalar fixture column.</summary>
    private const string Id = "id";

    /// <summary>Avro fixture schema.</summary>
    private const string Schema = """{"type":"record","name":"Row","fields":[{"name":"id","type":["null","int"]}]}""";

    /// <summary>Version-zero Delta log prefix.</summary>
    private const string DeltaInitial = "{\"protocol\":{\"minReaderVersion\":1,\"minWriterVersion\":2}}\n"
        + "{\"metaData\":{\"format\":{\"provider\":\"parquet\"},\"partitionColumns\":[],\"configuration\":{}}}\n";

    /// <summary>All optional formats require explicit registration before accessing a file.</summary>
    /// <param name="function">SQL reader name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroFunction)]
    [Arguments("read_orc")]
    [Arguments("read_xlsx")]
    [Arguments("iceberg_scan")]
    [Arguments("delta_scan")]
    public async Task RegistrationIsRequired(string function)
    {
        using var root = new TransferRoot();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM {function}('missing')", CancellationToken.None).ToArrayAsync())
            .Throws<NotSupportedException>();
    }

    /// <summary>Managed SQL reader names publish scalar-path and singleton-list table signatures.</summary>
    /// <param name="function">SQL reader name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroFunction)]
    [Arguments("read_orc")]
    [Arguments("read_xlsx")]
    [Arguments("iceberg_scan")]
    [Arguments("delta_scan")]
    public async Task PublishesTableSignatures(string function)
    {
        var sql = $"SELECT return_type, parameter_types, stability FROM reactivedb_functions() WHERE function_name = '{function}' AND function_type = 'table'";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(FixtureRows);
        var types = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            await Assert.That(row["return_type"]).IsEqualTo("TABLE");
            await Assert.That(row["stability"]).IsEqualTo("VOLATILE");
            var parameters = (IReadOnlyList<string>)row["parameter_types"]!;
            await Assert.That(parameters.Count).IsEqualTo(1);
            _ = types.Add(parameters[0]);
        }

        await Assert.That(types.Contains("VARCHAR")).IsTrue();
        await Assert.That(types.Contains("VARCHAR[]")).IsTrue();
    }

    /// <summary>Scalar values and nulls round-trip through SQL in all direct managed formats.</summary>
    /// <param name="format">Fixture format.</param>
    /// <param name="empty">Whether the container contains no rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("avro", false)]
    [Arguments("orc", false)]
    [Arguments("xlsx", false)]
    [Arguments("avro", true)]
    [Arguments("orc", true)]
    [Arguments("xlsx", true)]
    public async Task ReadsDeclaredLayouts(string format, bool empty)
    {
        using var root = new TransferRoot();
        await WriteAsync(root, format, empty);
        var reader = Reader(format);
        var options = Options($"read_{format}", reader);
        var query = root.Database.QueryFilesSqlAsync($"SELECT id FROM read_{format}('data.{format}')", options, CancellationToken.None);
        var rows = await query.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(empty ? 0 : FixtureRows);
        if (!empty)
        {
            await Assert.That(rows[0][Id]).IsEqualTo(1);
            await Assert.That(rows[1][Id]).IsNull();
        }

        var again = await query.ToArrayAsync();
        await Assert.That(again.Length).IsEqualTo(rows.Length);
    }

    /// <summary>Registered readers never admit remote resources or root escapes.</summary>
    /// <param name="path">Unauthorized resource.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("../outside.avro")]
    [Arguments("https://example.invalid/data.avro")]
    public async Task RejectsUnauthorizedInputs(string path)
    {
        using var root = new TransferRoot();
        var options = Options(AvroFunction, Reader("avro"));
        if (path.StartsWith("https", StringComparison.Ordinal))
        {
            await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM read_avro('{path}')", options, CancellationToken.None).ToArrayAsync())
                .Throws<NotSupportedException>();
        }
        else
        {
            await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM read_avro('{path}')", options, CancellationToken.None).ToArrayAsync())
                .Throws<UnauthorizedAccessException>();
        }
    }

    /// <summary>Unsupported reader options fail before the source opens.</summary>
    /// <param name="arguments">Unsupported call arguments.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("'missing', filename=true")]
    [Arguments("'missing', hive_partitioning=true")]
    [Arguments("'missing', header=false")]
    [Arguments("'missing', union_by_name=false")]
    [Arguments("'missing', hive_partitioning=false")]
    [Arguments("'missing', filename=false")]
    [Arguments("['missing','other']")]
    public async Task RejectsUnsupportedOptions(string arguments)
    {
        using var root = new TransferRoot();
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync($"SELECT * FROM read_avro({arguments})", Options(AvroFunction, Reader("avro")), CancellationToken.None).ToArrayAsync())
            .Throws<NotSupportedException>();
    }

    /// <summary>Iceberg empty snapshots keep their declared SQL layout and future versions fail by name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IcebergMetadataAndChildGrant()
    {
        using var root = new TransferRoot();
        var options = Options("iceberg_scan", IcebergTable.CreateSqlReader(Columns()));
        await File.WriteAllTextAsync(root.Combine(MetadataPath), """{"format-version":2}""");
        var rows = await root.Database.QueryFilesSqlAsync("SELECT id FROM iceberg_scan('metadata.json')", options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        await File.WriteAllTextAsync(root.Combine(MetadataPath), """{"format-version":4}""");
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT * FROM iceberg_scan('metadata.json')", options, CancellationToken.None).ToArrayAsync())
            .Throws<NotSupportedException>();
        await File.WriteAllTextAsync(root.Combine(MetadataPath), """{"format-version":2,"current-snapshot-id":1,"snapshots":[{"snapshot-id":1,"manifest-list":"../outside.avro"}]}""");
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT * FROM iceberg_scan('metadata.json')", options, CancellationToken.None).ToArrayAsync())
            .Throws<UnauthorizedAccessException>();
    }

    /// <summary>SQL traverses real Iceberg Avro manifests and active Avro data.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IcebergReadsManagedData()
    {
        using var root = new TransferRoot();
        await WriteAsync(root, "avro", false);
        var payload = await File.ReadAllBytesAsync(root.Combine("data.avro"));
        var files = await IcebergMixedFixture.FilesAsync(("data.avro", "AVRO", payload, FixtureRows));
        foreach (var file in files)
        {
            await File.WriteAllBytesAsync(root.Combine(file.Key), file.Value);
        }

        await File.WriteAllTextAsync(root.Combine(MetadataPath), """{"format-version":2,"current-snapshot-id":1,"snapshots":[{"snapshot-id":1,"manifest-list":"list"}]}""");
        var options = Options("iceberg_scan", IcebergTable.CreateSqlReader(Columns(), 1));
        var rows = await root.Database.QueryFilesSqlAsync("SELECT id FROM iceberg_scan('metadata.json')", options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(FixtureRows);
        await Assert.That(rows[0][Id]).IsEqualTo(1);
    }

    /// <summary>Delta JSON logs read real active Parquet files and reject named transformation features.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeltaReadsActiveFilesAndRejectsDeletionVectors()
    {
        using var root = new TransferRoot();
        _ = Directory.CreateDirectory(root.Combine("table/_delta_log"));
        var log = root.Combine("table/_delta_log/00000000000000000000.json");
        var action = """{"add":{"path":"data.parquet"}}""";
        await File.WriteAllTextAsync(log, $"{DeltaInitial}{action}");
        await using (var output = File.Create(root.Combine("table/data.parquet")))
        {
            IReadOnlyDictionary<string, object?>[] records = [new Dictionary<string, object?> { [Id] = 1 }];
            _ = await Parquet.WriteAsync(records.ToAsyncEnumerable(), new Dictionary<string, Type> { [Id] = typeof(int) }, output, CancellationToken.None);
        }

        var options = Options("delta_scan", DeltaLakeSnapshot.CreateSqlReader(Columns(), 0));
        var rows = await root.Database.QueryFilesSqlAsync("SELECT id FROM delta_scan('table')", options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][Id]).IsEqualTo(1);
        action = """{"add":{"path":"data.parquet","deletionVector":{}}}""";
        await File.WriteAllTextAsync(log, $"{DeltaInitial}{action}");
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT * FROM delta_scan('table')", options, CancellationToken.None).ToArrayAsync())
            .Throws<NotSupportedException>();
    }

    /// <summary>Declared schemas cannot silently discard a physical field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsSchemaDrift()
    {
        using var root = new TransferRoot();
        await WriteAsync(root, "avro", false);
        var options = Options(AvroFunction, AvroFile.CreateSqlReader(new Dictionary<string, string> { ["other"] = IntegerType }));
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT * FROM read_avro('data.avro')", options, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }

    /// <summary>An all-null physical field keeps its explicit SQL declaration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AllNullColumnsKeepDeclarations()
    {
        using var root = new TransferRoot();
        await using (var stream = File.Create(root.Combine("null.avro")))
        {
            IReadOnlyDictionary<string, object?>[] records = [new Dictionary<string, object?> { [Id] = null }];
            await AvroFile.WriteAsync(stream, Schema, records.ToAsyncEnumerable());
        }

        var options = Options(AvroFunction, Reader("avro"));
        var rows = await root.Database.QueryFilesSqlAsync("SELECT typeof(id) AS kind FROM read_avro('null.avro')", options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["kind"]).IsEqualTo(IntegerType);
    }

    /// <summary>Creates the explicit fixture declarations.</summary>
    /// <returns>Ordered declarations.</returns>
    private static Dictionary<string, string> Columns() => new() { [Id] = IntegerType };

    /// <summary>Creates a registration without enabling another format.</summary>
    /// <param name="function">SQL function name.</param>
    /// <param name="reader">Managed adapter.</param>
    /// <returns>Host options.</returns>
    private static FileQueryOptions Options(string function, SqlFileReader reader) => new(0) { Readers = new Dictionary<string, SqlFileReader> { [function] = reader } };

    /// <summary>Selects a concrete managed adapter.</summary>
    /// <param name="format">Fixture format.</param>
    /// <returns>Registered decoder.</returns>
    private static SqlFileReader Reader(string format) => format switch
    {
        "avro" => AvroFile.CreateSqlReader(Columns()),
        "orc" => OrcFile.CreateSqlReader(Columns()),
        _ => ExcelWorkbook.CreateSqlReader(Columns()),
    };

    /// <summary>Writes independently reopenable managed fixtures.</summary>
    /// <param name="root">Granted test directory.</param>
    /// <param name="format">Fixture format.</param>
    /// <param name="empty">Whether the fixture has no rows.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(TransferRoot root, string format, bool empty)
    {
        await using var stream = File.Create(root.Combine($"data.{format}"));
        object?[][] values = empty ? [] : [[1], [null]];
        if (format == "avro")
        {
            IReadOnlyDictionary<string, object?>[] records = empty ? [] : [new Dictionary<string, object?> { [Id] = 1 }, new Dictionary<string, object?> { [Id] = null }];
            await AvroFile.WriteAsync(stream, Schema, records.ToAsyncEnumerable());
        }
        else if (format == "orc")
        {
            await OrcFile.WriteAsync(stream, [new(Id, OrcColumnKind.Int)], values.ToAsyncEnumerable(), CancellationToken.None);
        }
        else
        {
            await ExcelWorkbook.WriteTypedAsync(stream, values.ToAsyncEnumerable(), CancellationToken.None);
        }
    }
}
