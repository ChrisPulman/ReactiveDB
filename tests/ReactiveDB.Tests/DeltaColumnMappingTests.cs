// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks column mapping rules that valid independent tables do not show.</summary>
public sealed class DeltaColumnMappingTests
{
    /// <summary>Physical name of the first column.</summary>
    private const string FirstPhysical = "p1";

    /// <summary>Physical name of the second column.</summary>
    private const string SecondPhysical = "p2";

    /// <summary>Two mapped primitive columns.</summary>
    private const string TwoColumns = """[{"name":"a","type":"integer","metadata":{"delta.columnMapping.id":1,"delta.columnMapping.physicalName":"p1"}},{"name":"b","type":"string","metadata":{"delta.columnMapping.id":2,"delta.columnMapping.physicalName":"p2"}}]""";

    /// <summary>Gets unsupported metadata.</summary>
    /// <returns>Protocol, metadata and message.</returns>
    public static IEnumerable<(string Protocol, string Metadata, string Message)> UnsupportedCases()
    {
        yield return (DeltaLogFixture.Protocol, Metadata("position", TwoColumns), "'position'");
        yield return (DeltaLogFixture.LegacyProtocol, Metadata("name", TwoColumns), "columnMapping");
        yield return (DeltaLogFixture.Protocol, Metadata("name", Column(1, FirstPhysical, """{"type":"interval"}""")), "'interval'");
        yield return (DeltaLogFixture.Protocol, """{"metaData":{"format":{"provider":"parquet"},"partitionColumns":[],"configuration":{"delta.newLayout":"x"}}}""", "'delta.newLayout'");
        yield return (DeltaLogFixture.Protocol, """{"metaData":{"format":{"provider":"parquet"},"partitionColumns":[],"configuration":{"delta.columnMapping.mode":"id"}}}""", "schemaString");
    }

    /// <summary>Gets metadata without column mapping.</summary>
    /// <returns>Metadata actions.</returns>
    public static IEnumerable<string> UnmappedCases()
    {
        yield return Metadata("none", TwoColumns);
        yield return """{"metaData":{"format":{"provider":"parquet"},"partitionColumns":[]}}""";
        yield return """{"metaData":{"format":{"provider":"parquet"},"partitionColumns":[],"configuration":{"application.owner":"x","delta.appendOnly":"true"}}}""";
    }

    /// <summary>Columns that the data file does not have are null, and unknown physical columns are not returned.</summary>
    /// <param name="mode">Mapping mode.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("name")]
    [Arguments("id")]
    public async Task ReturnsOnlyLogicalColumns(string mode)
    {
        const int droppedId = 9;
        var table = DeltaLogFixture.Table(DeltaLogFixture.Protocol, Metadata(mode, TwoColumns), DeltaLogFixture.Add);
        table.Files[DeltaLogFixture.DataPath] = await LakehouseFixture.ParquetAsync(
            [ParquetField.Scalar(FirstPhysical, typeof(int)).WithFieldId(1), ParquetField.Scalar("dropped", typeof(int)).WithFieldId(droppedId)],
            new Dictionary<string, object?> { [FirstPhysical] = 1, ["dropped"] = droppedId });

        await Assert.That(await DeltaLogFixture.ReadAsync(table)).IsEquivalentTo(["{a:1,b:null}"]);
    }

    /// <summary>Mapping by identifier needs identifiers that are present and distinct.</summary>
    /// <param name="first">First identifier, or a negative value for none.</param>
    /// <param name="second">Second identifier, or a negative value for none.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1, -1, "requires Parquet field identifiers")]
    [Arguments(1, 1, "repeats")]
    public async Task RejectsInvalidFileIdentifiers(int first, int second, string message)
    {
        var table = DeltaLogFixture.Table(DeltaLogFixture.Protocol, Metadata("id", TwoColumns), DeltaLogFixture.Add);
        table.Files[DeltaLogFixture.DataPath] = await LakehouseFixture.ParquetAsync(
            [Field(FirstPhysical, first), Field(SecondPhysical, second)],
            new Dictionary<string, object?> { [FirstPhysical] = 1, [SecondPhysical] = 1 });

        await Assert.That(async () => await DeltaLogFixture.ReadAsync(table)).Throws<FormatException>().WithMessageContaining(message);
    }

    /// <summary>A nested type in the schema must match the stored value.</summary>
    /// <param name="type">Declared type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""{"type":"struct","fields":[]}""")]
    [Arguments("""{"type":"map","keyType":"integer","valueType":{"type":"struct","fields":[]}}""")]
    [Arguments("""{"type":"map","keyType":{"type":"struct","fields":[]},"valueType":"integer"}""")]
    [Arguments("""{"type":"array","elementType":{"type":"struct","fields":[]}}""")]
    public async Task RejectsOtherNestedType(string type)
    {
        var table = DeltaLogFixture.Table(DeltaLogFixture.Protocol, Metadata("name", Column(1, FirstPhysical, type)), DeltaLogFixture.Add);
        table.Files[DeltaLogFixture.DataPath] = await LakehouseFixture.ParquetAsync([Field(FirstPhysical, 1)], new Dictionary<string, object?> { [FirstPhysical] = 1 });

        await Assert.That(async () => await DeltaLogFixture.ReadAsync(table)).Throws<FormatException>().WithMessageContaining("nested type");
    }

    /// <summary>Invalid mapping metadata fails while the log is read.</summary>
    /// <param name="fields">Schema fields.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[5]")]
    [Arguments("""[{"name":"a","type":"integer"}]""")]
    [Arguments("""[{"name":"a","type":"integer","metadata":{"delta.columnMapping.id":1}}]""")]
    [Arguments("""[{"name":"a","type":"integer","metadata":{"delta.columnMapping.physicalName":"p"}}]""")]
    [Arguments("""[{"name":"a","type":"integer","metadata":{"delta.columnMapping.id":"1","delta.columnMapping.physicalName":"p"}}]""")]
    [Arguments("""[{"name":"a","type":"integer","metadata":{"delta.columnMapping.id":1.5,"delta.columnMapping.physicalName":"p"}}]""")]
    [Arguments("""[{"name":"a","type":5,"metadata":{"delta.columnMapping.id":1,"delta.columnMapping.physicalName":"p"}}]""")]
    [Arguments("""[{"name":"a","type":"integer","metadata":{"delta.columnMapping.id":1,"delta.columnMapping.physicalName":"p"}},"""
        + """{"name":"b","type":"integer","metadata":{"delta.columnMapping.id":1,"delta.columnMapping.physicalName":"q"}}]""")]
    [Arguments("""[{"name":"a","type":"integer","metadata":{"delta.columnMapping.id":1,"delta.columnMapping.physicalName":"p"}},"""
        + """{"name":"b","type":"integer","metadata":{"delta.columnMapping.id":2,"delta.columnMapping.physicalName":"P"}}]""")]
    public async Task RejectsInvalidMapping(string fields)
    {
        var table = DeltaLogFixture.Table(DeltaLogFixture.Protocol, Metadata("name", fields));

        await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<FormatException>();
    }

    /// <summary>Unknown modes, types, properties and a missing feature are rejected by name.</summary>
    /// <param name="protocol">Protocol action.</param>
    /// <param name="metadata">Metadata action.</param>
    /// <param name="message">Expected message part.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedCases))]
    public async Task RejectsUnsupportedByName(string protocol, string metadata, string message)
    {
        var table = DeltaLogFixture.Table(protocol, metadata);

        await Assert.That(async () => await DeltaLogFixture.LoadAsync(table)).Throws<NotSupportedException>().WithMessageContaining(message);
    }

    /// <summary>A mapping mode of none reads physical names, and a table may omit its configuration.</summary>
    /// <param name="metadata">Metadata action.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(UnmappedCases))]
    public async Task ReadsUnmappedTable(string metadata)
    {
        var table = await DeltaLogFixture.NumbersAsync(1, DeltaLogFixture.LegacyProtocol, metadata, DeltaLogFixture.Add);

        await Assert.That(await DeltaLogFixture.ReadAsync(table)).IsEquivalentTo(["{n:0}"]);
    }

    /// <summary>Creates one integer field with an optional identifier.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="id">Identifier, or a negative value for none.</param>
    /// <returns>The field.</returns>
    private static ParquetField Field(string name, int id)
    {
        var field = ParquetField.Scalar(name, typeof(int));
        return id < 0 ? field : field.WithFieldId(id);
    }

    /// <summary>Creates a schema with one mapped column.</summary>
    /// <param name="id">Column identifier.</param>
    /// <param name="physical">Physical name.</param>
    /// <param name="type">Type JSON.</param>
    /// <returns>Schema fields.</returns>
    private static string Column(int id, string physical, string type) =>
        $$"""[{"name":"a","type":{{type}},"metadata":{"delta.columnMapping.id":{{id}},"delta.columnMapping.physicalName":"{{physical}}"} }]""";

    /// <summary>Creates a metadata action with column mapping.</summary>
    /// <param name="mode">Mapping mode.</param>
    /// <param name="fields">Schema fields.</param>
    /// <returns>The action.</returns>
    private static string Metadata(string mode, string fields)
    {
        var schema = System.Text.Json.JsonEncodedText.Encode($$"""{"type":"struct","fields":{{fields}}}""").ToString();
        return $$$"""{"metaData":{"format":{"provider":"parquet"},"schemaString":"{{{schema}}}","partitionColumns":[],"configuration":{"delta.columnMapping.mode":"{{{mode}}}"} } }""";
    }
}
