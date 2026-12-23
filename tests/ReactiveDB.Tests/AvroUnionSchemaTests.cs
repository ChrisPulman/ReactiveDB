// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation of Avro union branch declarations.</summary>
public sealed class AvroUnionSchemaTests
{
    /// <summary>Rejects invalid union shapes before reading data or writing a container header.</summary>
    /// <param name="fieldSchema">Invalid union schema for one record field.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[]")]
    [Arguments("""["null","int","string","int"]""")]
    [Arguments("""["null",{"type":"record","name":"Leaf","fields":[]},"string","Leaf"]""")]
    [Arguments("""["string","null",{"type":"int","logicalType":"date"},"int"]""")]
    [Arguments("[\"int\",[\"null\",\"string\"]]")]
    [Arguments("[[\"int\",\"long\"],\"null\"]")]
    [Arguments("[\"int\",\"int\"]")]
    [Arguments("[\"null\",\"null\"]")]
    [Arguments("[\"int\",{\"type\":\"int\",\"logicalType\":\"date\"}]")]
    [Arguments("[\"long\",{\"type\":\"long\",\"logicalType\":\"timestamp-millis\"}]")]
    [Arguments("[\"string\",{\"type\":\"string\",\"logicalType\":\"uuid\"}]")]
    [Arguments("[{\"type\":\"array\",\"items\":\"int\"},{\"type\":\"array\",\"items\":\"string\"}]")]
    [Arguments("[{\"type\":\"map\",\"values\":\"int\"},{\"type\":\"map\",\"values\":\"long\"}]")]
    [Arguments("[{\"type\":\"record\",\"name\":\"Leaf\",\"fields\":[]},\"Leaf\"]")]
    [Arguments("[{\"type\":\"record\",\"name\":\"Leaf\",\"namespace\":\"ns\",\"fields\":[]},\"ns.Leaf\"]")]
    [Arguments("[{\"type\":\"enum\",\"name\":\"Choice\",\"symbols\":[\"A\"]},\"Choice\"]")]
    [Arguments("[{\"type\":\"fixed\",\"name\":\"Fixed\",\"size\":1},\"Fixed\"]")]
    public async Task InvalidBranchesFailReaderAndWriter(string fieldSchema)
    {
        await using var source = AvroFixture.Open(fieldSchema, []);
        await Assert.That(async () => await AvroFile.ReadAsync(source, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();

        var schema = $"{{\"type\":\"record\",\"name\":\"sample\",\"fields\":[{{\"name\":\"v\",\"type\":{fieldSchema}}}]}}";
        IReadOnlyDictionary<string, object?>[] records = [];
        await using var destination = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(destination, schema, records.ToAsyncEnumerable(), cancellationToken: CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(destination.Length).IsEqualTo(0L);
    }
}
