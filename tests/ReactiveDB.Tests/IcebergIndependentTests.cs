// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reads Iceberg version 3 tables that independent writers made. See Fixtures/IcebergV3/PROVENANCE.md.</summary>
public sealed class IcebergIndependentTests
{
    /// <summary>Metadata from before the upgrade.</summary>
    private const string VersionTwoMetadata = "metadata/00001-v2-append.metadata.json";

    /// <summary>Rows of the typed defaults table.</summary>
    private const int DefaultRowCount = 3;

    /// <summary>Rows of the moved table.</summary>
    private const int MovedRowCount = 99;

    /// <summary>Rows from before the upgrade.</summary>
    private const int VersionTwoRowCount = 4;

    /// <summary>Identifier of the variant column.</summary>
    private const int VariantField = 2;

    /// <summary>Fixture folder.</summary>
    private const string Folder = "IcebergV3";

    /// <summary>Table with one deletion vector.</summary>
    private const string VectorTable = "deletion-vector";

    /// <summary>Metadata of the table with one deletion vector.</summary>
    private const string VectorMetadata = "metadata/v3.metadata.json";

    /// <summary>Table with added columns that have initial defaults.</summary>
    private const string DefaultTable = "initial-default";

    /// <summary>Metadata of the table with initial defaults.</summary>
    private const string DefaultMetadata = "metadata/v5.metadata.json";

    /// <summary>Table with stored and inherited row lineage.</summary>
    private const string LineageTable = "row-lineage";

    /// <summary>Metadata after the first append in version 3.</summary>
    private const string LineageMetadata = "metadata/00003-v3-append.metadata.json";

    /// <summary>Table that moved away from its recorded location.</summary>
    private const string MovedTable = "moved-table";

    /// <summary>Second metadata version.</summary>
    private const string SecondMetadata = "metadata/v2.metadata.json";

    /// <summary>Extracted table directory.</summary>
    private const string TableDirectory = "warehouse";

    /// <summary>SQL 64-bit integer declaration.</summary>
    private const string LongType = "BIGINT";

    /// <summary>Row lineage options.</summary>
    private static readonly IcebergReadOptions Lineage = new() { IncludeRowId = true, IncludeLastUpdatedSequenceNumber = true };

    /// <summary>The deletion vector applies only to the snapshot that has it.</summary>
    /// <param name="snapshotId">Snapshot, or null for the current one.</param>
    /// <param name="expected">Rows from the expected scan of the fixture.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null, "{id:2,data:'bravo',count:20}{id:3,data:'charlie',count:null}{id:5,data:'echo',count:50}{id:6,data:'foxtrot',count:60}{id:7,data:'golf',count:70}")]
    [Arguments(3_058_094_349_975_032_504, "{id:1,data:'alpha',count:10}{id:2,data:'bravo',count:20}{id:3,data:'charlie',count:null}{id:4,data:null,count:40}"
        + "{id:5,data:'echo',count:50}{id:6,data:'foxtrot',count:60}{id:7,data:'golf',count:70}")]
    public async Task AppliesDeletionVector(long? snapshotId, string expected)
    {
        var table = await LakehouseFixture.OpenAsync(Folder, VectorTable);

        await Assert.That(string.Concat(await ReadAsync(table, VectorMetadata, snapshotId))).IsEqualTo(expected);
    }

    /// <summary>A missing, short or damaged Puffin file is an error.</summary>
    /// <param name="keep">Bytes to keep.</param>
    /// <param name="damaged">Damaged byte.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(442, 0)]
    [Arguments(443, 0)]
    [Arguments(443, 4)]
    [Arguments(443, 12)]
    [Arguments(443, 442)]
    public async Task RejectsDamagedPuffin(int keep, int damaged)
    {
        var table = await LakehouseFixture.OpenAsync(Folder, VectorTable);
        var path = table.Find(".puffin");
        table.Files[path] = table.Files[path][..keep];
        table.Files[path][Math.Min(damaged, keep - 1)] ^= 1;

        await Assert.That(async () => await ReadAsync(table, VectorMetadata)).Throws<FormatException>();
        _ = table.Files.Remove(path);
        await Assert.That(async () => await ReadAsync(table, VectorMetadata)).Throws<KeyNotFoundException>();
    }

    /// <summary>Old data files get the initial default, and new files keep their stored values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AppliesInitialDefaults()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, DefaultTable);

        await Assert.That(string.Concat(await ReadAsync(table, DefaultMetadata))).IsEqualTo(
            "{id:1,data:'alpha',quantity:42,note:null,label:'none'}{id:2,data:'bravo',quantity:42,note:null,label:'none'}"
            + "{id:3,data:'charlie',quantity:7,note:'added',label:'given'}{id:4,data:null,quantity:9,note:null,label:null}");
        table.Replace(DefaultMetadata, "\"initial-default\":42", "\"initial-default\":\"42\"");
        await Assert.That(async () => await ReadAsync(table, DefaultMetadata)).Throws<FormatException>().WithMessageContaining("quantity");
    }

    /// <summary>Every primitive default has the value that the writer recorded. The test raises the format version of the file from 2 to 3.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AppliesTypedDefaults()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, "typed-defaults");
        var metadata = table.Find("9279b.metadata.json");
        await Assert.That((await ReadAsync(table, metadata)).Length).IsEqualTo(DefaultRowCount);
        table.Replace(metadata, "\"format-version\": 2", "\"format-version\":3,\"next-row-id\":0");

        var rows = await ReadAsync(table, metadata);

        await Assert.That(rows[0]).IsEqualTo(
            "{col1:'click',col_boolean:true,col_integer:342342,col_long:-9223372036854775808,col_float:0.34234,col_double:0.342343242342342,col_decimal:12345.00,"
            + "col_date:2003-10-20,col_time:00:00:00.0123450,col_timestamp:1970-01-01T00:00:00.0123450,col_timestamptz:1970-01-01T00:00:00.0123450Z,"
            + "col_string:'HELLO',col_uuid:f79c3e09-677c-4bbd-a479-3f349cb785e7,col_fixed:x010203FF03,col_binary:x0102}");
        table.Replace(metadata, "\"initial-default\": \"0102\"", "\"initial-default\": \"010\"");
        await Assert.That(async () => await ReadAsync(table, metadata)).Throws<FormatException>().WithMessageContaining("col_binary");
    }

    /// <summary>Row lineage is null before the upgrade, then stored or inherited.</summary>
    /// <param name="metadata">Metadata file.</param>
    /// <param name="snapshotId">Snapshot, or null for the current one.</param>
    /// <param name="expected">Rows from the expected query results of the fixture.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(LineageMetadata, null, "{id:1,val:'a',_row_id:0,_last_updated_sequence_number:1}{id:2,val:'b',_row_id:100,_last_updated_sequence_number:1}"
        + "{id:3,val:'c',_row_id:2,_last_updated_sequence_number:7}{id:4,val:'d',_row_id:103,_last_updated_sequence_number:9}{id:5,val:'e',_row_id:4,_last_updated_sequence_number:2}")]
    [Arguments(LineageMetadata, 1_111_111_111_111_111_111, "{id:1,val:'a',_row_id:null,_last_updated_sequence_number:null}{id:2,val:'b',_row_id:null,_last_updated_sequence_number:null}"
        + "{id:3,val:'c',_row_id:null,_last_updated_sequence_number:null}{id:4,val:'d',_row_id:null,_last_updated_sequence_number:null}")]
    [Arguments("metadata/00002-upgraded.metadata.json", null, "{id:1,val:'a',_row_id:null,_last_updated_sequence_number:null}{id:2,val:'b',_row_id:null,_last_updated_sequence_number:null}"
        + "{id:3,val:'c',_row_id:null,_last_updated_sequence_number:null}{id:4,val:'d',_row_id:null,_last_updated_sequence_number:null}")]
    public async Task ReadsRowLineage(string metadata, long? snapshotId, string expected)
    {
        var table = await LakehouseFixture.OpenAsync(Folder, LineageTable);

        await Assert.That(string.Concat(await ReadAsync(table, metadata, snapshotId, Lineage))).IsEqualTo(expected);
    }

    /// <summary>Row lineage needs metadata version 3.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsLineageBeforeVersionThree()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, LineageTable);

        await Assert.That(async () => await ReadAsync(table, VersionTwoMetadata, null, new() { IncludeRowId = true })).Throws<NotSupportedException>().WithMessageContaining("version 3");
        await Assert.That(async () => await ReadAsync(table, VersionTwoMetadata, null, new() { IncludeLastUpdatedSequenceNumber = true })).Throws<NotSupportedException>();
        await Assert.That((await ReadAsync(table, VersionTwoMetadata, null, new())).Length).IsEqualTo(VersionTwoRowCount);
    }

    /// <summary>A shredded variant column gives the original values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsShreddedVariant()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, "variant-shredded");

        await Assert.That(string.Concat(await ReadAsync(table, SecondMetadata))).IsEqualTo("{id:1,v:{\"a\":1}}{id:2,v:null}{id:3,v:{\"a\":3}}");
        table.Replace(SecondMetadata, "\"type\":\"variant\"", "\"type\":\"string\"");
        await Assert.That(async () => await ReadAsync(table, SecondMetadata)).Throws<FormatException>().WithMessageContaining("cannot be read as Text");
    }

    /// <summary>A partition value fills a column that the data files do not store.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsNanosecondPartitions()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, "nanosecond-partition");

        await Assert.That(string.Concat(await ReadAsync(table, SecondMetadata))).IsEqualTo(
            "{id:1,ts:1791540000123456789ns}{id:2,ts:1791540000123456790ns}{id:3,ts:-1ns}{id:4,ts:1970-01-01T00:00:00.0000000Z}{id:5,ts:null}");
        table.Replace(SecondMetadata, "\"partition-specs\":[{\"spec-id\":0", "\"partition-specs\":[{\"spec-id\":1");
        await Assert.That(async () => await ReadAsync(table, SecondMetadata)).Throws<FormatException>().WithMessageContaining("partition specification");
    }

    /// <summary>Bitmap counts outside the file are errors, while the undamaged table is readable.</summary>
    /// <param name="name">Case name.</param>
    /// <param name="isValid">Whether the bitmap is valid.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("valid", true)]
    [Arguments("count_huge", false)]
    [Arguments("count_negative", false)]
    [Arguments("count_truncated", false)]
    public async Task ChecksBitmapCount(string name, bool isValid)
    {
        var table = await LakehouseFixture.OpenAsync(Folder, "bitmap-count");
        var source = await LakehouseFixture.OpenAsync(Folder, "bare-vector");
        foreach (var file in source.Files)
        {
            table.Files.Add(file.Key, file.Value);
        }

        if (isValid)
        {
            await Assert.That(string.Concat(await ReadAsync(table, $"metadata/{name}.metadata.json"))).IsEqualTo("{id:1,source:'legacy'}{id:3,source:'legacy'}");
        }
        else
        {
            await Assert.That(async () => await ReadAsync(table, $"metadata/{name}.metadata.json")).Throws<FormatException>();
        }
    }

    /// <summary>A deletion vector outside a Puffin file is rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsBareVector()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, "bare-vector");

        await Assert.That(async () => await ReadAsync(table, "metadata/00002-legacy-bare-dv.metadata.json")).Throws<FormatException>().WithMessageContaining("Puffin footer");
    }

    /// <summary>Encrypted tables are rejected by name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsEncryptedTable()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, "encrypted");

        await Assert.That(async () => await ReadAsync(table, SecondMetadata)).Throws<NotSupportedException>().WithMessageContaining("encryption-keys");
        table.Replace(SecondMetadata, "\"encryption-keys\":[", "\"other\":[");
        await Assert.That(async () => await ReadAsync(table, SecondMetadata)).Throws<NotSupportedException>().WithMessageContaining("key-id");
    }

    /// <summary>Every primitive and nested variant encoding gives the documented value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsVariantValues()
    {
        var source = await LakehouseFixture.OpenAsync(Folder, "variant-values");
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        foreach (var file in source.Files)
        {
            if (!file.Key.EndsWith(".value", StringComparison.Ordinal))
            {
                continue;
            }

            var name = Path.GetFileNameWithoutExtension(file.Key);
            rows.Add(new Dictionary<string, object?> { ["name"] = name, ["v"] = new Dictionary<string, object?> { ["metadata"] = source.Files[$"{name}.metadata"], ["value"] = file.Value } });
        }

        var table = new IcebergLineageFixture { Fields = """{"id":1,"name":"name","required":true,"type":"string"},{"id":2,"name":"v","required":false,"type":"variant"}""" };
        ParquetField[] fields =
        [
            ParquetField.Scalar("name", typeof(string)).WithFieldId(1),
            ParquetField.Struct("v", [ParquetField.Scalar("metadata", typeof(byte[])), ParquetField.Scalar("value", typeof(byte[]))]).WithFieldId(VariantField),
        ];
        table.AddData(await LakehouseFixture.ParquetAsync(fields, [.. rows]), rows.Count);

        await Assert.That($"{string.Join('\n', await table.ReadAsync())}\n").IsEqualTo(await LakehouseFixture.ReadTextAsync(Folder, "variant-values.txt"));
    }

    /// <summary>SQL reads a moved table with its deletion vector and stays inside the granted root.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlReadsMovedTable()
    {
        using var root = new TransferRoot();
        await (await LakehouseFixture.OpenAsync(Folder, MovedTable)).ExtractAsync(root.Combine(TableDirectory));
        var reader = IcebergTable.CreateSqlReader(new Dictionary<string, string> { ["col"] = LongType });
        const string sql = $"SELECT COUNT(*) AS n, MIN(col) AS first FROM iceberg_scan('{TableDirectory}/{SecondMetadata}')";

        await Assert.That(await QueryAsync(root, sql, reader)).IsEquivalentTo(["{n:99,first:1}"]);
        var metadata = root.Combine($"{TableDirectory}/{SecondMetadata}");
        await File.WriteAllTextAsync(metadata, (await File.ReadAllTextAsync(metadata)).Replace("deletion_vectors/metadata/", "deletion_vectors/../../", StringComparison.Ordinal));
        await Assert.That(async () => await QueryAsync(root, sql, reader)).Throws<UnauthorizedAccessException>();
    }

    /// <summary>A reader observes the token of the binding and the token of the enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlReaderObservesBothTokens()
    {
        using var root = new TransferRoot();
        using var binding = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await (await LakehouseFixture.OpenAsync(Folder, MovedTable)).ExtractAsync(root.Combine(TableDirectory));
        var reader = IcebergTable.CreateSqlReader(new Dictionary<string, string> { ["col"] = LongType });
        var table = await reader(new(SqlFileAccess.Grant(root.Path)!, $"{TableDirectory}/{SecondMetadata}"), binding.Token);

        await Assert.That(await table.Rows.CountAsync(enumeration.Token)).IsEqualTo(MovedRowCount);
        await enumeration.CancelAsync();
        await Assert.That(async () => await table.Rows.CountAsync(enumeration.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>SQL reads defaults, lineage columns and variants.</summary>
    /// <param name="name">Archive name.</param>
    /// <param name="metadata">Metadata file.</param>
    /// <param name="columns">Declared columns.</param>
    /// <param name="select">Selected values.</param>
    /// <param name="expected">Expected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(
        DefaultTable,
        DefaultMetadata,
        "id BIGINT|data VARCHAR|quantity INTEGER|note VARCHAR|label VARCHAR",
        "id, quantity, label",
        "{id:1,quantity:42,label:'none'}{id:2,quantity:42,label:'none'}{id:3,quantity:7,label:'given'}{id:4,quantity:9,label:null}")]
    [Arguments(
        LineageTable,
        LineageMetadata,
        "id INTEGER|val VARCHAR|_row_id BIGINT|_last_updated_sequence_number BIGINT",
        "id, _row_id, _last_updated_sequence_number",
        "{id:1,_row_id:0,_last_updated_sequence_number:1}{id:2,_row_id:100,_last_updated_sequence_number:1}"
        + "{id:3,_row_id:2,_last_updated_sequence_number:7}{id:4,_row_id:103,_last_updated_sequence_number:9}{id:5,_row_id:4,_last_updated_sequence_number:2}")]
    [Arguments(LineageTable, LineageMetadata, "id INTEGER|val VARCHAR|_row_id BIGINT", "id, _row_id", "{id:1,_row_id:0}{id:2,_row_id:100}{id:3,_row_id:2}{id:4,_row_id:103}{id:5,_row_id:4}")]
    [Arguments("variant-shredded", SecondMetadata, "id INTEGER|v VARIANT", "id, v", "{id:1,v:{\"a\":1}}{id:2,v:null}{id:3,v:{\"a\":3}}")]
    [Arguments(VectorTable, VectorMetadata, "id BIGINT|data VARCHAR|count INTEGER", "id", "{id:2}{id:3}{id:5}{id:6}{id:7}")]
    public async Task SqlReadsVersionThree(string name, string metadata, string columns, string select, string expected)
    {
        using var root = new TransferRoot();
        await (await LakehouseFixture.OpenAsync(Folder, name)).ExtractAsync(root.Combine(TableDirectory));
        var declared = new Dictionary<string, string>();
        foreach (var column in columns.Split('|'))
        {
            var parts = column.Split(' ');
            declared.Add(parts[0], parts[1]);
        }

        var rows = await QueryAsync(root, $"SELECT {select} FROM iceberg_scan('{TableDirectory}/{metadata}')", IcebergTable.CreateSqlReader(declared));

        await Assert.That(string.Concat(rows)).IsEqualTo(expected);
        _ = declared.Remove("id");
        await Assert.That(async () => await QueryAsync(root, $"SELECT * FROM iceberg_scan('{TableDirectory}/{metadata}')", IcebergTable.CreateSqlReader(declared))).Throws<FormatException>();
    }

    /// <summary>Runs one SQL query with a table reader.</summary>
    /// <param name="root">Granted root.</param>
    /// <param name="sql">Query.</param>
    /// <param name="reader">Table reader.</param>
    /// <returns>Rows as text.</returns>
    private static Task<string[]> QueryAsync(TransferRoot root, string sql, SqlFileReader reader)
    {
        var options = new FileQueryOptions(0) { Readers = new Dictionary<string, SqlFileReader> { ["iceberg_scan"] = reader } };
        return LakehouseFixture.DescribeAsync(root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None));
    }

    /// <summary>Reads one snapshot through the direct API.</summary>
    /// <param name="table">Table files.</param>
    /// <param name="metadata">Metadata path.</param>
    /// <param name="snapshotId">Snapshot, or null for the current one.</param>
    /// <param name="options">Scan options.</param>
    /// <returns>Rows as text.</returns>
    private static async Task<string[]> ReadAsync(LakehouseFixture table, string metadata, long? snapshotId = null, IcebergReadOptions? options = null)
    {
        await using var stream = new MemoryStream(table.Files[metadata]);
        var snapshot = await IcebergTable.ReadSnapshotAsync(stream, snapshotId, CancellationToken.None);
        var rows = options is null
            ? IcebergTable.ReadAsync(snapshot!, table.ResolveMoved, CancellationToken.None)
            : IcebergTable.ReadAsync(snapshot!, options, table.ResolveMoved, CancellationToken.None);
        return await LakehouseFixture.DescribeAsync(rows);
    }
}
