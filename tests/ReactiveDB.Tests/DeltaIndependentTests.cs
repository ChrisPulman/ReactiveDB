// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reads Delta tables that independent writers made. See Fixtures/Delta/PROVENANCE.md.</summary>
public sealed class DeltaIndependentTests
{
    /// <summary>Fixture folder.</summary>
    private const string Folder = "Delta";

    /// <summary>Table with checkpoints, deletion vectors, partitions and column mapping by name.</summary>
    private const string MappedByName = "mapping-by-name";

    /// <summary>Table with column mapping by identifier and nested types.</summary>
    private const string MappedById = "mapping-by-id";

    /// <summary>Table with one deletion vector file.</summary>
    private const string VectorFile = "vector-file";

    /// <summary>Newest version of the table mapped by name.</summary>
    private const long NewestMapped = 15;

    /// <summary>SQL text type.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>Live rows of that version. The file statistics in its log give the same count.</summary>
    private const int NewestMappedRows = 35;

    /// <summary>Version after the only commit of the table mapped by identifier.</summary>
    private const long FutureVersion = 2;

    /// <summary>Rows of the table mapped by identifier.</summary>
    private const int NestedRowCount = 6;

    /// <summary>Extracted table directory.</summary>
    private const string TableDirectory = "warehouse";

    /// <summary>SQL integer declaration.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Reads the whole table.</summary>
    private const string SelectAll = $"SELECT * FROM delta_scan('{TableDirectory}')";

    /// <summary>A checkpoint without the older commits gives the same snapshot as the JSON log alone.</summary>
    /// <param name="name">Archive name.</param>
    /// <param name="checkpoint">Checkpoint version.</param>
    /// <param name="version">Snapshot version.</param>
    /// <param name="rowCount">Live rows according to the log statistics.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("multi-part-checkpoint", 1, 1, 31)]
    [Arguments("v2-checkpoint-json", 2, 2, 10)]
    [Arguments("v2-checkpoint-parquet", 2, 2, 10)]
    [Arguments(MappedByName, 10, 10, 40)]
    [Arguments(MappedByName, 10, 12, 38)]
    [Arguments(MappedByName, 10, 15, 35)]
    public async Task CheckpointEqualsJsonLog(string name, long checkpoint, long version, int rowCount)
    {
        var table = await LakehouseFixture.OpenAsync(Folder, name);
        var replayed = await DeltaLakeSnapshot.LoadAsync(version, table.Resolve, CancellationToken.None);
        for (var commit = 0; commit <= checkpoint; commit++)
        {
            _ = table.Files.Remove($"_delta_log/{commit:D20}.json");
        }

        var snapshot = await DeltaLakeSnapshot.LoadAsync(version, table.Resolve, table.List, CancellationToken.None);

        await Assert.That(snapshot.Version).IsEqualTo(version);
        await Assert.That(snapshot.ActiveFiles).IsEquivalentTo(replayed.ActiveFiles);
        foreach (var path in snapshot.ActiveFiles)
        {
            await Assert.That(LakehouseFixture.Describe(snapshot.GetPartitionValues(path))).IsEqualTo(LakehouseFixture.Describe(replayed.GetPartitionValues(path)));
        }

        var rows = await LakehouseFixture.DescribeAsync(snapshot.ReadAsync(table.Resolve, CancellationToken.None));
        await Assert.That(rows).IsEquivalentTo(await LakehouseFixture.DescribeAsync(replayed.ReadAsync(table.Resolve, CancellationToken.None)));
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(version, table.Resolve, CancellationToken.None)).Throws<FileNotFoundException>();
    }

    /// <summary>Damaged, missing or incomplete checkpoints fail and never lose rows.</summary>
    /// <param name="name">Archive name.</param>
    /// <param name="suffix">Damaged file.</param>
    /// <param name="keep">Bytes to keep, or a negative value to remove the file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("v2-checkpoint-json", "0a8d73ee-aa83-49d0-9583-c99db75b89b2.parquet", -1)]
    [Arguments("v2-checkpoint-json", "0a8d73ee-aa83-49d0-9583-c99db75b89b2.parquet", 9000)]
    [Arguments("v2-checkpoint-parquet", "33321cc1-9c55-4d1f-8511-fafe6d2e1133.parquet", -1)]
    [Arguments("v2-checkpoint-parquet", "e8fa2696-9728-4e9c-b285-634743fdd4fb.parquet", 9000)]
    [Arguments("multi-part-checkpoint", "0000000002.0000000002.parquet", 9000)]
    [Arguments(MappedByName, "checkpoint.parquet", 9000)]
    public async Task RejectsDamagedCheckpoint(string name, string suffix, int keep)
    {
        var table = await LakehouseFixture.OpenAsync(Folder, name);
        var path = table.Find(suffix);
        if (keep < 0)
        {
            _ = table.Files.Remove(path);
        }
        else
        {
            table.Files[path] = table.Files[path][..keep];
        }

        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(NewestMapped, table.Resolve, table.List, CancellationToken.None)).Throws<Exception>();
    }

    /// <summary>An incomplete multi-part checkpoint is ignored while the JSON log is complete.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoresIncompleteCheckpoint()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, "multi-part-checkpoint");
        var replayed = await DeltaLakeSnapshot.LoadAsync(1, table.Resolve, CancellationToken.None);
        _ = table.Files.Remove(table.Find("0000000001.0000000002.parquet"));

        var snapshot = await DeltaLakeSnapshot.LoadAsync(1, table.Resolve, table.List, CancellationToken.None);

        await Assert.That(snapshot.ActiveFiles).IsEquivalentTo(replayed.ActiveFiles);
        _ = table.Files.Remove("_delta_log/00000000000000000000.json");
        await Assert.That(async () => await DeltaLakeSnapshot.LoadAsync(1, table.Resolve, table.List, CancellationToken.None))
            .Throws<FormatException>().WithMessageContaining("does not contain commit 0");
    }

    /// <summary>A deletion vector file removes exactly the rows it marks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AppliesVectorFile()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, VectorFile);
        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, table.Resolve, CancellationToken.None);

        var identifiers = await snapshot.ReadAsync(table.Resolve, CancellationToken.None).Select(static row => row["id"]).ToArrayAsync();

        await Assert.That(LakehouseFixture.Describe(identifiers)).IsEqualTo("[3,4,5,6,7,8,9]");
    }

    /// <summary>Every damaged byte of a deletion vector frame is found.</summary>
    /// <param name="offset">Damaged byte.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(20)]
    [Arguments(42)]
    [Arguments(43)]
    public async Task RejectsDamagedVectorFile(int offset)
    {
        var table = await LakehouseFixture.OpenAsync(Folder, VectorFile);
        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, table.Resolve, CancellationToken.None);
        table.Files[table.Find(".bin")][offset] ^= 1;

        await Assert.That(async () => await snapshot.ReadAsync(table.Resolve, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>A missing deletion vector file is an error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMissingVectorFile()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, VectorFile);
        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, table.Resolve, CancellationToken.None);
        _ = table.Files.Remove(table.Find(".bin"));

        await Assert.That(async () => await snapshot.ReadAsync(table.Resolve, CancellationToken.None).ToArrayAsync()).Throws<FileNotFoundException>();
    }

    /// <summary>Column mapping by identifier restores logical names at every nesting level.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MapsNestedColumnsById()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, MappedById);
        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, table.Resolve, CancellationToken.None);

        var rows = await LakehouseFixture.DescribeAsync(snapshot.ReadAsync(table.Resolve, CancellationToken.None));

        await Assert.That(rows.Length).IsEqualTo(NestedRowCount);
        await Assert.That(rows[1]).IsEqualTo(
            "{ByteType:1,ShortType:1,IntegerType:1,LongType:1,FloatType:1,DoubleType:1,decimal:1.00,BooleanType:false,StringType:'1',BinaryType:x31,DateType:2021-11-18,"
            + "TimestampType:1970-01-01T00:00:00.0010000Z,nested_struct:{aa:'1',ac:{aca:1}},array_of_prims:[1,2],array_of_arrays:[[1,2],[3,4]],array_of_map_of_arrays:[<1=[2,3],2=[4,5]>],"
            + "array_of_structs:[{ab:1},{ab:1}],struct_of_arrays_maps_of_structs:{aa:[1,2],ab:<[1,2]={aca:3}>},map_of_prims:<1=2,3=4>,map_of_rows:<2={ab:20}>,"
            + "map_of_arrays:<1=[1,null,2],2=[]>,map_of_maps:<1=<1=1>,2=<3=1>>}");
    }

    /// <summary>Mapping by identifier rejects data files whose identifiers do not match a declared nested type.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMismatchedIdentifiers()
    {
        var table = await LakehouseFixture.OpenAsync(Folder, MappedById);
        const string log = "_delta_log/00000000000000000000.json";
        table.Replace(log, "\\\"delta.columnMapping.id\\\":13,", "\\\"delta.columnMapping.id\\\":31,");
        table.Replace(log, "\\\"delta.columnMapping.id\\\":17,", "\\\"delta.columnMapping.id\\\":13,");
        table.Replace(log, "\\\"delta.columnMapping.id\\\":31,", "\\\"delta.columnMapping.id\\\":17,");
        var snapshot = await DeltaLakeSnapshot.LoadAsync(0, table.Resolve, CancellationToken.None);

        await Assert.That(async () => await snapshot.ReadAsync(table.Resolve, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>SQL uses checkpoints, deletion vectors, partitions and mapped names together.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlReadsMappedTable()
    {
        using var root = new TransferRoot();
        var table = await LakehouseFixture.OpenAsync(Folder, MappedByName);
        var replayed = await DeltaLakeSnapshot.LoadAsync(NewestMapped, table.Resolve, CancellationToken.None);
        var expected = await LakehouseFixture.DescribeAsync(replayed.ReadAsync(table.Resolve, CancellationToken.None));
        _ = table.Files.Remove("_delta_log/00000000000000000000.json");
        await table.ExtractAsync(root.Combine(TableDirectory));
        var reader = DeltaLakeSnapshot.CreateSqlReader(new Dictionary<string, string> { ["col1"] = IntegerType, ["col2"] = TextType, ["part"] = IntegerType }, NewestMapped);

        var rows = await LakehouseFixture.DescribeAsync(root.Database.QueryFilesSqlAsync(SelectAll, Options(reader), CancellationToken.None));

        await Assert.That(rows).IsEquivalentTo(expected);
        foreach (var path in Directory.EnumerateFiles(root.Combine(TableDirectory), "*.bin"))
        {
            await File.WriteAllBytesAsync(path, []);
        }

        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(SelectAll, Options(reader), CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>A reader observes the token of the binding and the token of the enumeration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlReaderObservesBothTokens()
    {
        using var root = new TransferRoot();
        using var binding = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await (await LakehouseFixture.OpenAsync(Folder, MappedByName)).ExtractAsync(root.Combine(TableDirectory));
        var reader = DeltaLakeSnapshot.CreateSqlReader(new Dictionary<string, string> { ["col1"] = IntegerType, ["col2"] = TextType, ["part"] = IntegerType }, NewestMapped);
        var table = await reader(new(SqlFileAccess.Grant(root.Path)!, TableDirectory), binding.Token);

        await Assert.That(await table.Rows.CountAsync(enumeration.Token)).IsEqualTo(NewestMappedRows);
        await enumeration.CancelAsync();
        await Assert.That(async () => await table.Rows.CountAsync(enumeration.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>SQL declares nested columns of a table mapped by identifier.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlReadsNestedMapping()
    {
        using var root = new TransferRoot();
        var table = await LakehouseFixture.OpenAsync(Folder, MappedById);
        await table.ExtractAsync(root.Combine(TableDirectory));
        var columns = new Dictionary<string, string>
        {
            ["ByteType"] = "TINYINT",
            ["ShortType"] = "SMALLINT",
            ["IntegerType"] = IntegerType,
            ["LongType"] = "BIGINT",
            ["FloatType"] = "FLOAT",
            ["DoubleType"] = "DOUBLE",
            ["decimal"] = "DECIMAL(10,2)",
            ["BooleanType"] = "BOOLEAN",
            ["StringType"] = TextType,
            ["BinaryType"] = "BLOB",
            ["DateType"] = "DATE",
            ["TimestampType"] = "TIMESTAMPTZ",
            ["nested_struct"] = "STRUCT(aa VARCHAR, ac STRUCT(aca INTEGER))",
            ["array_of_prims"] = "INTEGER[]",
            ["array_of_arrays"] = "INTEGER[][]",
            ["array_of_map_of_arrays"] = "MAP(INTEGER, INTEGER[])[]",
            ["array_of_structs"] = "STRUCT(ab INTEGER)[]",
            ["struct_of_arrays_maps_of_structs"] = "STRUCT(aa INTEGER[], ab MAP(INTEGER[], STRUCT(aca INTEGER)))",
            ["map_of_prims"] = "MAP(INTEGER, BIGINT)",
            ["map_of_rows"] = "MAP(INTEGER, STRUCT(ab BIGINT))",
            ["map_of_arrays"] = "MAP(BIGINT, INTEGER[])",
            ["map_of_maps"] = "MAP(BIGINT, MAP(INTEGER, INTEGER))",
        };

        var rows = await LakehouseFixture.DescribeAsync(root.Database.QueryFilesSqlAsync(
            $"SELECT struct_extract(nested_struct, 'aa') AS aa, map_of_rows, array_of_structs, struct_of_arrays_maps_of_structs FROM delta_scan('{TableDirectory}') WHERE IntegerType = 1",
            Options(DeltaLakeSnapshot.CreateSqlReader(columns, 0)),
            CancellationToken.None));

        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]).IsEqualTo("{aa:'1',map_of_rows:<2={ab:20}>,array_of_structs:[{ab:1},{ab:1}],struct_of_arrays_maps_of_structs:{aa:[1,2],ab:<[1,2]={aca:3}>}}");
        var future = Options(DeltaLakeSnapshot.CreateSqlReader(columns, FutureVersion));
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(SelectAll, future, CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>().WithMessageContaining("does not contain commit 1");
    }

    /// <summary>Registers one table reader.</summary>
    /// <param name="reader">Reader.</param>
    /// <returns>Query options.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FileQueryOptions Options(SqlFileReader reader) => new(0) { Readers = new Dictionary<string, SqlFileReader> { ["delta_scan"] = reader } };
}
