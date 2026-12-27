// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks schemas, defaults and metadata of Iceberg version 3 tables.</summary>
public sealed class IcebergSchemaTests
{
    /// <summary>Canonical text of the first row.</summary>
    private const string FirstRow = "{n:0}";

    /// <summary>Second row count or snapshot.</summary>
    private const int Second = 2;

    /// <summary>Column that every data file of this class stores.</summary>
    private const string Stored = """{"id":1,"name":"n","required":false,"type":"int"},""";

    /// <summary>Metadata with two branches, one tag and a snapshot log.</summary>
    private const string References = """
        "next-row-id":0,"snapshot-log":[{"timestamp-ms":1,"snapshot-id":1}],
        "refs":{"main":{"snapshot-id":1,"type":"branch"},"dev":{"snapshot-id":1,"type":"branch"},"old":{"snapshot-id":1,"type":"tag"}}
        """;

    /// <summary>An added column of every supported type is null in old data files.</summary>
    /// <param name="type">Type JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"unknown\"")]
    [Arguments("\"boolean\"")]
    [Arguments("\"timestamp_ns\"")]
    [Arguments("\"timestamptz_ns\"")]
    [Arguments("\"variant\"")]
    [Arguments("\"fixed[16]\"")]
    [Arguments("\"decimal(38, 38)\"")]
    [Arguments("""{"type":"struct","fields":[{"id":3,"name":"a","required":true,"type":"int"}]}""")]
    [Arguments("""{"type":"list","element-id":3,"element-required":false,"element":"unknown"}""")]
    [Arguments("""{"type":"map","key-id":3,"key":"string","value-id":4,"value-required":true,"value":"int"}""")]
    public async Task ReadsAddedColumn(string type)
    {
        var table = await TableAsync($$"""{"id":2,"name":"v","required":false,"type":{{type}},"initial-default":null}""");

        await Assert.That(await table.ReadAsync()).IsEquivalentTo(["{n:0,v:null}"]);
    }

    /// <summary>Types without an engine representation are rejected by name.</summary>
    /// <param name="type">Type JSON.</param>
    /// <param name="name">Expected name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"geometry\"", "'geometry'")]
    [Arguments("\"geometry(srid:4326)\"", "'geometry(srid:4326)'")]
    [Arguments("\"geography(srid:4326, vincenty)\"", "'geography(srid:4326, vincenty)'")]
    [Arguments("\"file\"", "'file'")]
    [Arguments("\"fixed[0]\"", "'fixed[0]'")]
    [Arguments("\"fixed[x]\"", "'fixed[x]'")]
    [Arguments("\"fixed[4\"", "'fixed[4'")]
    [Arguments("\"decimal(0,0)\"", "'decimal(0,0)'")]
    [Arguments("\"decimal(39,2)\"", "'decimal(39,2)'")]
    [Arguments("\"decimal(5,6)\"", "'decimal(5,6)'")]
    [Arguments("\"decimal(5,x)\"", "'decimal(5,x)'")]
    [Arguments("\"decimal(5)\"", "'decimal(5)'")]
    [Arguments("\"decimal(5,2\"", "'decimal(5,2'")]
    [Arguments("""{"type":"vector"}""", "'vector'")]
    public async Task RejectsUnsupportedType(string type, string name)
    {
        var table = await TableAsync($$"""{"id":2,"name":"v","required":false,"type":{{type}}}""");

        await Assert.That(async () => await table.ReadAsync()).Throws<NotSupportedException>().WithMessageContaining(name);
    }

    /// <summary>Incomplete or ambiguous fields are errors.</summary>
    /// <param name="field">Field JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("5")]
    [Arguments("""{"id":2,"name":"n","required":false,"type":"int"}""")]
    [Arguments("""{"id":1,"name":"v","required":false,"type":"int"}""")]
    [Arguments("""{"id":2,"name":"v","required":false}""")]
    [Arguments("""{"id":2,"name":"v","type":"int"}""")]
    [Arguments("""{"id":2,"name":"v","required":"no","type":"int"}""")]
    [Arguments("""{"id":2,"name":"v","required":true,"type":"unknown"}""")]
    [Arguments("""{"id":2,"name":"v","required":true,"type":"int"}""")]
    [Arguments("""{"id":2,"name":"v","required":false,"type":5}""")]
    [Arguments("""{"id":2,"name":"v","required":false,"type":{"type":"struct"}}""")]
    [Arguments("""{"id":2,"name":"v","required":false,"type":{"type":"struct","fields":{}}}""")]
    [Arguments("""{"id":2,"name":"v","required":false,"type":{"type":"list","element-id":3,"element-required":false}}""")]
    [Arguments("""{"id":2,"name":"v","required":false,"type":{"type":"list","element-required":false,"element":"int"}}""")]
    public async Task RejectsInvalidField(string field)
    {
        var table = await TableAsync(field);

        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>();
    }

    /// <summary>Defaults of each type use the engine value of that type.</summary>
    /// <param name="type">Type JSON.</param>
    /// <param name="value">Default JSON.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"boolean\"", "false", "false")]
    [Arguments("\"decimal(38,2)\"", "\"-12345678901234567890123456789012345.67\"", "-12345678901234567890123456789012345.67")]
    [Arguments("\"timestamp\"", "\"2024-02-29T23:59:59\"", "2024-02-29T23:59:59.0000000")]
    [Arguments("\"timestamp_ns\"", "\"2024-02-29T23:59:59.123456789\"", "1709251199123456789ns")]
    [Arguments("\"timestamptz_ns\"", "\"1969-12-31T23:59:59.999999999+00:00\"", "-1ns")]
    [Arguments("\"timestamptz\"", "\"1969-12-31T23:59:59.5+00:00\"", "1969-12-31T23:59:59.5000000Z")]
    [Arguments("""{"type":"struct","fields":[{"id":3,"name":"a","required":true,"type":"int","initial-default":5},{"id":4,"name":"b","required":false,"type":"int"}]}""", "{}", "{a:5,b:null}")]
    public async Task ReadsDefault(string type, string value, string expected)
    {
        var table = await TableAsync($$"""{"id":2,"name":"v","required":true,"type":{{type}},"initial-default":{{value}}}""");

        await Assert.That(await table.ReadAsync()).IsEquivalentTo([$"{{n:0,v:{expected}}}"]);
    }

    /// <summary>A default that does not match its type is an error that names the field.</summary>
    /// <param name="type">Type JSON.</param>
    /// <param name="value">Default JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"boolean\"", "1")]
    [Arguments("\"int\"", "2147483648")]
    [Arguments("\"int\"", "true")]
    [Arguments("\"long\"", "9223372036854775808")]
    [Arguments("\"long\"", "\"1\"")]
    [Arguments("\"float\"", "\"1\"")]
    [Arguments("\"double\"", "\"1\"")]
    [Arguments("\"decimal(4,2)\"", "12.34")]
    [Arguments("\"decimal(4,2)\"", "\"12.3\"")]
    [Arguments("\"decimal(4,2)\"", "\"123.45\"")]
    [Arguments("\"date\"", "\"2023-02-29\"")]
    [Arguments("\"time\"", "\"24:00:00\"")]
    [Arguments("\"time\"", "\"23:60:00\"")]
    [Arguments("\"time\"", "5")]
    [Arguments("\"timestamp\"", "\"2024-02-29T24:00:00\"")]
    [Arguments("\"timestamp\"", "5")]
    [Arguments("\"timestamp\"", "\"2024-02-29\"")]
    [Arguments("\"timestamp\"", "\"2024-02-29T23:59:59,5\"")]
    [Arguments("\"timestamp\"", "\"2024-02-29T23:59:59.1234567890\"")]
    [Arguments("\"timestamp\"", "\"2024-02-29T23:59:59..5\"")]
    [Arguments("\"timestamptz\"", "\"2024-02-29T23:59:59\"")]
    [Arguments("\"string\"", "5")]
    [Arguments("\"uuid\"", "\"5\"")]
    [Arguments("\"fixed[2]\"", "\"00\"")]
    [Arguments("\"binary\"", "5")]
    [Arguments("\"binary\"", "\"0g\"")]
    [Arguments("\"binary\"", "\"000\"")]
    [Arguments("""{"type":"struct","fields":[]}""", "{\"3\":5}")]
    [Arguments("""{"type":"struct","fields":[]}""", "5")]
    public async Task RejectsInvalidDefault(string type, string value)
    {
        var table = await TableAsync($$"""{"id":2,"name":"added","required":false,"type":{{type}},"initial-default":{{value}}}""");

        await Assert.That(async () => await table.ReadAsync()).Throws<FormatException>().WithMessageContaining("'added'");
    }

    /// <summary>Types that must default to null reject other defaults.</summary>
    /// <param name="type">Type JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"variant\"")]
    [Arguments("\"unknown\"")]
    [Arguments("""{"type":"list","element-id":3,"element-required":false,"element":"int"}""")]
    public async Task RejectsUnsupportedDefault(string type)
    {
        var table = await TableAsync($$"""{"id":2,"name":"added","required":false,"type":{{type}},"initial-default":[]}""");

        await Assert.That(async () => await table.ReadAsync()).Throws<NotSupportedException>().WithMessageContaining("'added'");
    }

    /// <summary>A binary default is a separate array in every row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IsolatesBinaryDefault()
    {
        var table = new IcebergLineageFixture { Fields = """{"id":2,"name":"v","required":false,"type":"binary","initial-default":"01"}""" };
        await table.AddNumbersAsync(Second);
        var rows = await (await table.OpenAsync(new())).ToArrayAsync();
        ((byte[])rows[0]["v"]!)[0]++;

        await Assert.That(LakehouseFixture.Describe(rows[1])).IsEqualTo("{v:x01}");
    }

    /// <summary>Invalid version 3 metadata is an error that names the member.</summary>
    /// <param name="old">Metadata text.</param>
    /// <param name="replacement">Changed text.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"next-row-id\":0", "\"other\":0", "'next-row-id'")]
    [Arguments("\"next-row-id\":0", "\"next-row-id\":-1", "next-row-id")]
    [Arguments("\"first-row-id\":0", "\"first-row-id\":-1", "first-row-id")]
    [Arguments("\"current-schema-id\":0", "\"current-schema-id\":7", "schema 7")]
    [Arguments("\"schemas\":[", "\"schemas\":[{\"schema-id\":0,\"fields\":[]},", "repeats a schema")]
    [Arguments("\"schemas\":[", "\"schemas\":5,\"other\":[", "'schemas'")]
    [Arguments("\"partition-specs\":[", "\"other\":[", "'partition-specs'")]
    [Arguments("\"partition-specs\":[", "\"partition-specs\":[{\"spec-id\":0,\"fields\":[]},", "repeats a partition")]
    [Arguments("\"spec-id\":0,\"fields\"", "\"spec-id\":0,\"other\"", "'fields'")]
    public async Task RejectsInvalidMetadata(string old, string replacement, string message)
    {
        var table = await TableAsync("""{"id":2,"name":"v","required":false,"type":"int"}""");
        await table.WriteAsync();
        table.Table.Replace(IcebergLineageFixture.MetadataPath, old, replacement);
        await using var metadata = new MemoryStream(table.Table.Files[IcebergLineageFixture.MetadataPath]);

        await Assert.That(async () => await IcebergTable.ReadSnapshotAsync(metadata, null, CancellationToken.None)).Throws<FormatException>().WithMessageContaining(message);
    }

    /// <summary>Only used encryption keys are rejected.</summary>
    /// <param name="metadata">Metadata members.</param>
    /// <param name="snapshot">Snapshot members.</param>
    /// <param name="message">Expected message part, or null for a readable table.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"next-row-id\":0,\"encryption-keys\":[]", "\"key-id\":null", null)]
    [Arguments("\"next-row-id\":0,\"encryption-keys\":null", "\"first-row-id\":0", null)]
    [Arguments("\"next-row-id\":0,\"encryption-keys\":[{\"key-id\":\"a\"}]", "\"first-row-id\":0", "encryption-keys")]
    [Arguments("\"next-row-id\":0", "\"key-id\":\"a\"", "key-id")]
    public async Task ChecksEncryption(string metadata, string snapshot, string? message)
    {
        var table = new IcebergLineageFixture { MetadataMembers = metadata, SnapshotMembers = snapshot };
        await table.AddNumbersAsync(1);

        if (message is null)
        {
            await Assert.That(await table.ReadAsync()).IsEquivalentTo([FirstRow]);
        }
        else
        {
            await Assert.That(async () => await table.ReadAsync()).Throws<NotSupportedException>().WithMessageContaining(message);
        }
    }

    /// <summary>The current snapshot and a branch use the current schema. A selected snapshot and a tag use their own.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectsSchema()
    {
        var table = new IcebergLineageFixture { MetadataMembers = References };
        await table.AddNumbersAsync(1);
        await table.WriteAsync();
        table.Table.Replace(IcebergLineageFixture.MetadataPath, "\"current-schema-id\":0", "\"current-schema-id\":1");
        table.Table.Replace(IcebergLineageFixture.MetadataPath, "\"schemas\":[", "\"schemas\":[{\"schema-id\":1,\"fields\":[{\"id\":1,\"name\":\"renamed\",\"required\":false,\"type\":\"long\"}]},");
        var content = table.Table.Files[IcebergLineageFixture.MetadataPath];

        foreach (var name in new[] { "main", "dev", "old" })
        {
            var expected = name == "old" ? FirstRow : "{renamed:0}";
            await Assert.That(await ReadAsync(table, await IcebergTable.ReadReferenceAsync(new MemoryStream(content), name, CancellationToken.None))).IsEqualTo(expected);
        }

        await Assert.That(await ReadAsync(table, await IcebergTable.ReadSnapshotAsync(new MemoryStream(content), 1, CancellationToken.None))).IsEqualTo(FirstRow);
        await Assert.That(await ReadAsync(table, await IcebergTable.ReadSnapshotAsync(new MemoryStream(content), null, CancellationToken.None))).IsEqualTo("{renamed:0}");
        await Assert.That(await ReadAsync(table, await IcebergTable.ReadSnapshotAtAsync(new MemoryStream(content), DateTimeOffset.UnixEpoch.AddDays(1), CancellationToken.None))).IsEqualTo(FirstRow);
    }

    /// <summary>Snapshots compare by their public values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ComparesSnapshots()
    {
        var table = new IcebergLineageFixture();
        await table.AddNumbersAsync(1);
        await table.WriteAsync();
        var snapshot = await IcebergTable.ReadSnapshotAsync(new MemoryStream(table.Table.Files[IcebergLineageFixture.MetadataPath]), null, CancellationToken.None);
        var same = new IcebergSnapshot(snapshot!.SnapshotId, snapshot.ManifestList, snapshot.SchemaId);

        await Assert.That(snapshot.Equals(same)).IsTrue();
        await Assert.That(snapshot.GetHashCode()).IsEqualTo(same.GetHashCode());
        await Assert.That(snapshot.Equals(same with { SnapshotId = Second })).IsFalse();
        await Assert.That(snapshot.Equals((IcebergSnapshot?)null)).IsFalse();
    }

    /// <summary>Reads one snapshot.</summary>
    /// <param name="table">Table.</param>
    /// <param name="snapshot">Snapshot.</param>
    /// <returns>Rows as text.</returns>
    private static async Task<string> ReadAsync(IcebergLineageFixture table, IcebergSnapshot? snapshot) =>
        string.Concat(await LakehouseFixture.DescribeAsync(IcebergTable.ReadAsync(snapshot!, table.Table.Resolve, CancellationToken.None)));

    /// <summary>Creates a table with one stored row and one more schema field.</summary>
    /// <param name="field">Field JSON.</param>
    /// <returns>The table.</returns>
    private static async Task<IcebergLineageFixture> TableAsync(string field)
    {
        var table = new IcebergLineageFixture { Fields = Stored + field };
        await table.AddNumbersAsync(1);
        return table;
    }
}
