// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Validates partition metadata and its declared schema.</summary>
public sealed class DeltaLakePartitionSchemaTests
{
    /// <summary>Rejects malformed partition schemas.</summary>
    /// <param name="schema">Schema JSON.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("not json")]
    [Arguments("[]")]
    [Arguments("{\"type\":\"integer\",\"fields\":[]}")]
    [Arguments("{\"type\":\"struct\"}")]
    [Arguments("{\"type\":\"struct\",\"fields\":{}}")]
    [Arguments("{\"type\":\"struct\",\"fields\":[{}]}")]
    [Arguments("{\"type\":\"struct\",\"fields\":[{\"name\":\"x\"}]}")]
    [Arguments("{\"type\":\"struct\",\"fields\":[{\"name\":\"X\",\"type\":\"integer\"}]}")]
    [Arguments("{\"type\":\"struct\",\"fields\":[{\"name\":\"x\",\"type\":\"integer\"},{\"name\":\"X\",\"type\":\"integer\"}]}")]
    [Arguments("{}")]
    [Arguments("{\"type\":1,\"fields\":[]}")]
    [Arguments("{\"type\":\"struct\",\"fields\":[null]}")]
    [Arguments("{\"type\":\"struct\",\"fields\":[{\"name\":null,\"type\":\"integer\"}]}")]
    [Arguments("{\"type\":\"struct\",\"fields\":[{\"name\":\"\",\"type\":\"integer\"}]}")]
    [Arguments("{\"type\":\"struct\",\"fields\":[{\"name\":\"x\",\"type\":null}]}")]
    [Arguments("{\"type\":\"struct\",\"fields\":[{\"name\":\"x\",\"type\":\"\"}]}")]
    public async Task RejectsMalformedSchema(string schema) =>
        await Assert.That(async () => await DeltaLakeFixture.ReplayAsync(Metadata(schema))).Throws<FormatException>();

    /// <summary>Requires schema information for partitioned tables.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RequiresPartitionSchema() =>
        await Assert.That(static async () => await DeltaLakeFixture.ReplayAsync(
            "{\"metaData\":{\"partitionColumns\":[\"x\"],\"format\":{\"provider\":\"parquet\"}}}"))
            .Throws<NotSupportedException>();

    /// <summary>Rejects complex partition values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsComplexPartition() =>
        await Assert.That(static async () => await DeltaLakeFixture.ReplayAsync(Metadata(
            "{\"type\":\"struct\",\"fields\":[{\"name\":\"x\",\"type\":{\"type\":\"array\",\"elementType\":\"integer\"}}]}")))
            .Throws<NotSupportedException>();

    /// <summary>Accepts a primitive partition field.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AcceptsPrimitivePartition()
    {
        var snapshot = await DeltaLakeFixture.ReplayAsync(Metadata("{\"type\":\"struct\",\"fields\":[{\"name\":\"x\",\"type\":\"integer\"}]}"));
        await Assert.That(snapshot.ActiveFiles.Count).IsEqualTo(0);
    }

    /// <summary>Rejects missing or malformed partition declarations.</summary>
    /// <param name="action">Metadata action.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("""{"metaData":{"format":{"provider":"parquet"}}}""")]
    [Arguments("""{"metaData":{"format":{"provider":"parquet"},"partitionColumns":{}}}""")]
    [Arguments("""{"metaData":{"format":{"provider":"parquet"},"partitionColumns":["id","ID"]}}""")]
    public async Task InvalidColumns(string action) =>
        await Assert.That(async () => await DeltaLakeFixture.ReplayAsync(action)).Throws<FormatException>();

    /// <summary>Rejects other physical providers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task OtherProvider() =>
        await Assert.That(static async () => await DeltaLakeFixture.ReplayAsync("""{"metaData":{"format":{"provider":"orc"},"partitionColumns":[]}}""")).Throws<NotSupportedException>();

    /// <summary>Serializes a partitioned metadata action.</summary>
    /// <param name="schema">Schema JSON text.</param>
    /// <returns>Metadata action JSON.</returns>
    private static string Metadata(string schema) =>
        $$$"""
        {"metaData":{"format":{"provider":"parquet"},"partitionColumns":["x"],"schemaString":"{{{JsonEncodedText.Encode(schema)}}}"}}
        """;
}
