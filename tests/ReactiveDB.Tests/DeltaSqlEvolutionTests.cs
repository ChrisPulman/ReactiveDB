// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks SQL scans of Delta tables whose files were written with different schemas.</summary>
public sealed class DeltaSqlEvolutionTests
{
    /// <summary>First data file.</summary>
    private const string OldPath = "a.parquet";

    /// <summary>Second data file.</summary>
    private const string NewPath = "b.parquet";

    /// <summary>Column in every file.</summary>
    private const string Key = "n";

    /// <summary>Column added after the first file.</summary>
    private const string Added = "extra";

    /// <summary>Integer declaration.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Text declaration.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>Value in the second file.</summary>
    private const int SecondValue = 2;

    /// <summary>Adds the first file.</summary>
    private const string AddOld = """{"add":{"path":"a.parquet","partitionValues":{}}}""";

    /// <summary>Reads a column that was added later as null from an older file.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MissingColumnsAreNull()
    {
        var table = DeltaLogFixture.Table(
            DeltaLogFixture.LegacyProtocol,
            Metadata("""{"name":"n","type":"integer"},{"name":"extra","type":"string"}"""),
            AddOld,
            """{"add":{"path":"b.parquet","partitionValues":{}}}""");
        table.Files[OldPath] = await FileAsync([ParquetField.Scalar(Key, typeof(int))], (Key, 1));
        table.Files[NewPath] = await FileAsync([ParquetField.Scalar(Key, typeof(int)), ParquetField.Scalar(Added, typeof(string))], (Key, SecondValue), (Added, "x"));

        await Assert.That(await QueryAsync(table, (Key, IntegerType), (Added, TextType))).IsEqualTo("{n:1,extra:null}{n:2,extra:'x'}");
        await Assert.That(async () => await QueryAsync(table, (Key, IntegerType), ("unknown", TextType))).Throws<FormatException>();
    }

    /// <summary>Reads a nested field that was added later as null, and matches names regardless of case.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MissingNestedFieldsAreNull()
    {
        var table = DeltaLogFixture.Table(
            DeltaLogFixture.LegacyProtocol,
            Metadata("""{"name":"s","type":{"type":"struct","fields":[{"name":"n","type":"integer"},{"name":"extra","type":"string"}]}}"""),
            AddOld);
        table.Files[OldPath] = await FileAsync([ParquetField.Struct("S", [ParquetField.Scalar(Key, typeof(int))])], ("S", new Dictionary<string, object?> { [Key] = 1 }));

        await Assert.That(await QueryAsync(table, ("s", "STRUCT(n INTEGER, extra VARCHAR)"))).IsEqualTo("{s:{n:1,extra:null}}");
    }

    /// <summary>Appends partition values after the data columns.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PartitionColumnsKeepTheirLogValues()
    {
        var table = DeltaLogFixture.Table(
            DeltaLogFixture.LegacyProtocol,
            Metadata("""{"name":"p","type":"string"},{"name":"n","type":"integer"},{"name":"extra","type":"string"}""", "\"p\""),
            """{"add":{"path":"a.parquet","partitionValues":{"p":"west"}}}""");
        table.Files[OldPath] = await FileAsync([ParquetField.Scalar(Key, typeof(int))], (Key, 1));

        await Assert.That(await QueryAsync(table, ("p", TextType), (Key, IntegerType), (Added, TextType))).IsEqualTo("{p:'west',n:1,extra:null}");
    }

    /// <summary>Reads the physical columns when the log has no schema text.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MissingSchemaKeepsPhysicalColumns()
    {
        var table = DeltaLogFixture.Table(
            DeltaLogFixture.LegacyProtocol,
            """{"metaData":{"format":{"provider":"parquet"},"schemaString":null,"partitionColumns":[],"configuration":{}}}""",
            AddOld);
        table.Files[OldPath] = await FileAsync([ParquetField.Scalar(Key, typeof(int))], (Key, 1));

        await Assert.That(await QueryAsync(table, (Key, IntegerType))).IsEqualTo("{n:1}");
    }

    /// <summary>Accepts explicit nulls for the optional members of a remove action.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RemoveAcceptsNullPartitionValues()
    {
        var table = await DeltaLogFixture.NumbersAsync(1, DeltaLogFixture.LegacyProtocol, DeltaLogFixture.Metadata, AddOld, DeltaLogFixture.Add);
        table.Write(DeltaLogFixture.NextCommit, """{"remove":{"path":"a.parquet","dataChange":true,"extendedFileMetadata":null,"partitionValues":null,"size":null}}""");

        var snapshot = await DeltaLogFixture.LoadAsync(table, 1);

        await Assert.That(snapshot.ActiveFiles).IsEquivalentTo([DeltaLogFixture.DataPath]);
    }

    /// <summary>Builds the metadata action.</summary>
    /// <param name="fields">Schema fields.</param>
    /// <param name="partitions">Quoted partition names.</param>
    /// <returns>JSON action.</returns>
    private static string Metadata(string fields, string partitions = "")
    {
        var schema = JsonEncodedText.Encode($$"""{"type":"struct","fields":[{{fields}}]}""");
        return $$$"""{"metaData":{"format":{"provider":"parquet"},"schemaString":"{{{schema}}}","partitionColumns":[{{{partitions}}}],"configuration":{} } }""";
    }

    /// <summary>Writes one row.</summary>
    /// <param name="fields">File schema.</param>
    /// <param name="values">Row values.</param>
    /// <returns>Parquet file.</returns>
    private static Task<byte[]> FileAsync(ParquetField[] fields, params (string Name, object? Value)[] values)
    {
        var row = new Dictionary<string, object?>();
        foreach (var (name, value) in values)
        {
            row.Add(name, value);
        }

        return LakehouseFixture.ParquetAsync(fields, row);
    }

    /// <summary>Scans the first version through SQL.</summary>
    /// <param name="table">Table files.</param>
    /// <param name="columns">Declared columns.</param>
    /// <returns>Described rows.</returns>
    private static async Task<string> QueryAsync(LakehouseFixture table, params (string Name, string Type)[] columns)
    {
        using var root = new TransferRoot();
        await table.ExtractAsync(root.Combine(nameof(table)));
        var declared = new Dictionary<string, string>();
        foreach (var (name, type) in columns)
        {
            declared.Add(name, type);
        }

        var options = new FileQueryOptions(0) { Readers = new Dictionary<string, SqlFileReader> { ["delta_scan"] = DeltaLakeSnapshot.CreateSqlReader(declared, 0) } };
        return string.Concat(await LakehouseFixture.DescribeAsync(root.Database.QueryFilesSqlAsync("SELECT * FROM delta_scan('table')", options, CancellationToken.None)));
    }
}
