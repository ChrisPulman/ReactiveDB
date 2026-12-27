// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks row lineage, deletion vectors and manifests of Iceberg version 3 tables.</summary>
public sealed class IcebergLineageTests
{
    /// <summary>Manifest field for encryption.</summary>
    private const string KeyMetadata = "key_metadata";

    /// <summary>Manifest field for assigned rows.</summary>
    private const string FirstRowId = "first_row_id";

    /// <summary>Rows in the data file.</summary>
    private const int RowCount = 4;

    /// <summary>Row identifiers and sequence numbers.</summary>
    private static readonly IcebergReadOptions Lineage = new() { IncludeRowId = true, IncludeLastUpdatedSequenceNumber = true };

    /// <summary>Gets a deletion vector that marks row 3.</summary>
    private static byte[] Vector => DeletionBitmapFixture.Frame(Convert.FromHexString("D1D339640100000000000000000000003A3000000100000000000000100000000300"));

    /// <summary>Files without their own first row identifier follow each other in the manifest.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AssignsRowIds()
    {
        const int firstFileRows = 2;
        const long storedRow = 50;
        const long manifestRow = 10;
        const long manifestSequence = 6;
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(firstFileRows);
        await table.AddNumbersAsync(1, ("file_path", "second.parquet"), (FirstRowId, storedRow), ("sequence_number", 1L));
        await table.AddNumbersAsync(1, ("file_path", "third.parquet"));
        table.Manifest[FirstRowId] = manifestRow;
        table.Manifest["sequence_number"] = manifestSequence;

        await Assert.That(string.Concat(await table.ReadAsync(Lineage))).IsEqualTo(
            "{n:0,_row_id:10,_last_updated_sequence_number:6}{n:0,_row_id:12,_last_updated_sequence_number:6}{n:0,_row_id:50,_last_updated_sequence_number:1}{n:1,_row_id:11,_last_updated_sequence_number:6}");
        await Assert.That(await table.ReadAsync(new() { IncludeRowId = true })).Contains("{n:1,_row_id:11}");
        await Assert.That(await table.ReadAsync(new() { IncludeLastUpdatedSequenceNumber = true })).Contains("{n:1,_last_updated_sequence_number:6}");
        table.Manifest[FirstRowId] = null;
        await Assert.That(await table.ReadAsync(new() { IncludeRowId = true })).Contains("{n:1,_row_id:null}");
    }

    /// <summary>Stored lineage must be nonnegative 64-bit integers, and its column names are reserved.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidStoredLineage()
    {
        const int rowIdField = 2_147_483_540;
        foreach (var (type, value) in new (Type Type, object Value)[] { (typeof(long), -1L), (typeof(int), 1) })
        {
            var invalid = new IcebergLineageFixture();
            invalid.AddData(await LakehouseFixture.ParquetAsync([ParquetField.Scalar("id", type).WithFieldId(rowIdField)], new Dictionary<string, object?> { ["id"] = value }), 1);
            await Assert.That(await invalid.ReadAsync()).IsEquivalentTo(["{n:null}"]);
            await Assert.That(async () => await invalid.ReadAsync(Lineage)).Throws<FormatException>().WithMessageContaining("row lineage");
        }

        var table = new IcebergLineageFixture { Fields = """{"id":1,"name":"_row_id","required":false,"type":"int"}""" };
        await table.AddNumbersAsync(1);
        await Assert.That(async () => await table.ReadAsync(Lineage)).Throws<FormatException>().WithMessageContaining("reserved name");
    }

    /// <summary>A deletion vector replaces the position deletes of its data file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VectorReplacesPositionDeletes()
    {
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(RowCount);
        await table.AddPositionsAsync(0, 1);
        await Assert.That(await table.ReadAsync()).IsEquivalentTo(["{n:2}", "{n:3}"]);
        table.AddVector(Vector, 1);
        await Assert.That(await table.ReadAsync(new() { IncludeRowId = true })).IsEquivalentTo(["{n:0,_row_id:0}", "{n:1,_row_id:1}", "{n:2,_row_id:2}"]);
        table.AddVector(Vector, 1);
        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("only one deletion vector");
    }

    /// <summary>A vector that belongs to other data is an error, and a vector for a removed file has no effect.</summary>
    /// <param name="name">Changed entry value.</param>
    /// <param name="value">New value.</param>
    /// <param name="message">Expected message part, or null when the vector has no effect.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("referenced_data_file", "removed.parquet", null)]
    [Arguments("referenced_data_file", null, "'referenced_data_file'")]
    [Arguments("content", 2, "position delete")]
    [Arguments("content", 0, "delete file content")]
    [Arguments("content_offset", null, "'content_offset'")]
    [Arguments("content_offset", 5L, "does not describe")]
    [Arguments("content_size_in_bytes", 9L, "does not describe")]
    [Arguments("file_size_in_bytes", 9L, "another size")]
    [Arguments("record_count", 2L, "does not describe")]
    [Arguments("sequence_number", 0L, "older than its data file")]
    public async Task ChecksVectorEntry(string name, object? value, string? message)
    {
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(RowCount);
        table.AddVector(Vector, 1, (name, value));

        if (message is null)
        {
            await Assert.That((await table.ReadAsync()).Length).IsEqualTo(RowCount);
        }
        else
        {
            await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining(message);
        }
    }

    /// <summary>A vector must have the partition specification of its data file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsVectorOfOtherPartition()
    {
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(RowCount);
        table.AddVector(Vector, 1);
        table.DeleteManifest["partition_spec_id"] = 1;

        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("another partition");
    }

    /// <summary>Puffin footers that do not describe the vector are errors.</summary>
    /// <param name="old">Footer text.</param>
    /// <param name="replacement">Changed text.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"blobs\"", "\"other\"", "blobs array")]
    [Arguments("\"blobs\":[", "\"blobs\":5,\"other\":[", "blobs array")]
    [Arguments("{\"blobs\":", "[", "blobs array")]
    [Arguments("\"offset\":4", "\"offset\":3", "does not describe")]
    [Arguments("\"cardinality\":\"1\"", "\"cardinality\":\"2\"", "does not describe")]
    [Arguments("data.parquet", "other.parquet", "does not describe")]
    [Arguments("\"properties\"", "\"other\"", "does not describe")]
    [Arguments("\"properties\":{", "\"properties\":{\"a\":\"b\"},\"other\":{", "'referenced-data-file'")]
    public async Task RejectsInvalidFooter(string old, string replacement, string message)
    {
        var footer = IcebergLineageFixture.Footer(Vector.Length, 1).Replace(old, replacement, StringComparison.Ordinal);
        if (footer[0] == '[')
        {
            footer = "[]";
        }

        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(RowCount);
        table.AddVector(Vector, footer, 1);

        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining(message);
    }

    /// <summary>Unsupported Puffin content is rejected by name, and an explicit null codec is allowed.</summary>
    /// <param name="old">Footer text.</param>
    /// <param name="replacement">Changed text.</param>
    /// <param name="isValid">Whether the footer is supported.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("deletion-vector-v1", "apache-datasketches-theta-v1", false)]
    [Arguments("\"fields\":[]", "\"compression-codec\":\"zstd\"", false)]
    [Arguments("\"fields\":[]", "\"compression-codec\":null", true)]
    public async Task ChecksBlobType(string old, string replacement, bool isValid)
    {
        var footer = IcebergLineageFixture.Footer(Vector.Length, 1).Replace(old, replacement, StringComparison.Ordinal);
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(RowCount);
        table.AddVector(Vector, footer, 1);

        if (isValid)
        {
            await Assert.That((await table.ReadAsync()).Length).IsEqualTo(RowCount - 1);
        }
        else
        {
            await Assert.That(async () => await table.ReadAsync()).Throws<NotSupportedException>().WithMessageContaining("Puffin blob type");
        }
    }

    /// <summary>Damaged Puffin identifiers, sizes and flags are errors.</summary>
    /// <param name="fromEnd">Distance of the damaged byte from the end.</param>
    /// <param name="value">New byte.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, 0)]
    [Arguments(5, 1)]
    [Arguments(9, 0x80)]
    [Arguments(9, 0x7f)]
    [Arguments(12, 0)]
    public async Task RejectsDamagedTail(int fromEnd, byte value)
    {
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(RowCount);
        table.AddVector(Vector, 1);
        table.Table.Files[IcebergLineageFixture.VectorPath][^fromEnd] = value;

        await Assert.That(async () => await table.ReadAsync()).Throws<Exception>();
    }

    /// <summary>A vector range cannot leave the content of its file.</summary>
    /// <param name="offset">Declared offset.</param>
    /// <param name="size">Declared size.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(3L, 40L)]
    [Arguments(4L, 7L)]
    [Arguments(4L, 9_223_372_036_854_775_807L)]
    [Arguments(9_223_372_036_854_775_807L, 40L)]
    public async Task RejectsVectorRange(long offset, long size)
    {
        var footer = IcebergLineageFixture.Footer(Vector.Length, 1)
            .Replace("\"offset\":4", $"\"offset\":{offset}", StringComparison.Ordinal)
            .Replace($"\"length\":{Vector.Length}", $"\"length\":{size}", StringComparison.Ordinal);
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(RowCount);
        table.AddVector(Vector, footer, 1, ("content_offset", offset), ("content_size_in_bytes", size));

        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("outside its file");
    }

    /// <summary>A file without space for a footer is truncated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsShortPuffin()
    {
        var content = "PFA1PFA1"u8.ToArray();
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(RowCount);
        table.AddVector(Vector, 1, ("file_size_in_bytes", (long)content.Length));
        table.Table.Files[IcebergLineageFixture.VectorPath] = content;

        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("too short");
    }

    /// <summary>A stream without a length cannot prove the vector range.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiresSeekablePuffin()
    {
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(RowCount);
        table.AddVector(Vector, 1);
        await table.WriteAsync();
        var snapshot = await IcebergTable.ReadSnapshotAsync(new MemoryStream(table.Table.Files[IcebergLineageFixture.MetadataPath]), null, CancellationToken.None);
        async ValueTask<Stream> Resolve(string path, CancellationToken token)
        {
            var stream = await table.Table.Resolve(path, token);
            return path == IcebergLineageFixture.VectorPath ? new System.IO.Compression.DeflateStream(stream, System.IO.Compression.CompressionMode.Decompress) : stream;
        }

        await Assert.That(async () => await IcebergTable.ReadAsync(snapshot!, Resolve, CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>().WithMessageContaining("seekable");
    }

    /// <summary>A data file must have the declared number of rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOtherRowCount()
    {
        var table = new IcebergLineageFixture();
        table.AddData(await LakehouseFixture.ParquetAsync([ParquetField.Scalar("n", typeof(int)).WithFieldId(1)], DeltaLogFixture.Numbers(1)), RowCount);

        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("row count");
    }

    /// <summary>Encrypted manifests and files are rejected by name.</summary>
    /// <param name="inList">Whether the manifest list has the key.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RejectsKeyMetadata(bool inList)
    {
        byte[] key = [1];
        var table = new IcebergLineageFixture();
        if (inList)
        {
            table.Manifest[KeyMetadata] = key;
            await table.AddNumbersAsync(1);
        }
        else
        {
            await table.AddNumbersAsync(1, (KeyMetadata, key));
        }

        await Assert.That(async () => await table.ReadAsync()).Throws<NotSupportedException>().WithMessageContaining(KeyMetadata);
    }

    /// <summary>Identity partition values fill missing columns, while other transforms do not.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsPartitionConstants()
    {
        const string values = "p";
        const int unknownSpecification = 9;
        var table = new IcebergLineageFixture
        {
            Fields = """{"id":1,"name":"n","required":false,"type":"int"},{"id":2,"name":"p","required":false,"type":"binary"},{"id":3,"name":"b","required":false,"type":"int"}""",
            Specifications = """{"spec-id":0,"fields":[{"source-id":1,"field-id":1000,"transform":"identity","name":"n"},{"source-id":2,"field-id":1001,"transform":"identity","name":"p"},{"source-id":3,"field-id":1002,"transform":"bucket[4]","name":"b"}]}""",
            PartitionFields = """{"name":"p","type":["null","bytes"]}""",
        };
        await table.AddNumbersAsync(1, ("partition", new Dictionary<string, object?> { [values] = new byte[] { 1 } }));
        await Assert.That(await table.ReadAsync()).IsEquivalentTo(["{n:0,p:x01,b:null}"]);

        table.Specifications = table.Specifications.Replace("\"name\":\"p\"", "\"name\":\"renamed\"", StringComparison.Ordinal);
        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("'renamed'");
        table.Manifest["partition_spec_id"] = unknownSpecification;
        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("unknown partition specification");
    }

    /// <summary>The public overload checks its arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChecksArguments()
    {
        var snapshot = new IcebergSnapshot(1, "list.avro", null);
        var table = new LakehouseFixture();
        await Assert.That(() => IcebergTable.ReadAsync(null!, Lineage, table.Resolve, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => IcebergTable.ReadAsync(snapshot, (IcebergReadOptions)null!, table.Resolve, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => IcebergTable.ReadAsync(snapshot, Lineage, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => IcebergTable.ReadAsync(snapshot, Lineage, table.Resolve, CancellationToken.None)).Throws<NotSupportedException>();
    }

    /// <summary>SQL resolves paths next to the metadata unless the table recorded another location.</summary>
    /// <param name="directory">Directory of the metadata file.</param>
    /// <param name="location">Recorded location JSON.</param>
    /// <param name="prefix">Prefix of recorded paths.</param>
    /// <param name="isValid">Whether the table is readable.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("table", "null", "", true)]
    [Arguments("table/metadata", "5", "", true)]
    [Arguments("table/metadata", "\"\"", "", true)]
    [Arguments("table/metadata", "\"s3://bucket/t/\"", "s3://bucket/t/metadata/", true)]
    [Arguments("table/metadata", "\"file:///old/t\"", "file:/old/t/metadata/", true)]
    [Arguments("table/metadata", "\"s3://bucket/t\"", "s3://bucket/other/metadata/", false)]
    [Arguments("table/other", "\"s3://bucket/t\"", "s3://bucket/t/other/", false)]
    public async Task SqlRelocatesTable(string directory, string location, string prefix, bool isValid)
    {
        using var root = new TransferRoot();
        var table = new IcebergLineageFixture { MetadataMembers = $"\"next-row-id\":0,\"location\":{location}" };
        await table.AddNumbersAsync(1);
        await table.WriteAsync();
        table.Table.Replace(IcebergLineageFixture.MetadataPath, "\"manifest-list\":\"", $"\"manifest-list\":\"{prefix}");
        await table.Table.ExtractAsync(root.Combine(directory));
        var reader = IcebergTable.CreateSqlReader(new Dictionary<string, string> { ["n"] = "INTEGER" });
        var options = new FileQueryOptions(0) { Readers = new Dictionary<string, SqlFileReader> { ["iceberg_scan"] = reader } };
        var sql = $"SELECT n FROM iceberg_scan('{directory}/{IcebergLineageFixture.MetadataPath}')";

        if (isValid)
        {
            await Assert.That(await LakehouseFixture.DescribeAsync(root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None))).IsEquivalentTo(["{n:0}"]);
        }
        else
        {
            await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, options, CancellationToken.None).ToArrayAsync()).Throws<NotSupportedException>();
        }
    }
}
