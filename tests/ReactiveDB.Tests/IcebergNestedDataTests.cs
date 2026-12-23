// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested Avro data through Iceberg manifest traversal.</summary>
public sealed class IcebergNestedDataTests
{
    /// <summary>Top-level label.</summary>
    private const string Label = "label";

    /// <summary>Expected collection length.</summary>
    private const int PairSize = 2;

    /// <summary>Sample map value.</summary>
    private const int SampleValue = 7;

    /// <summary>Avro date epoch year.</summary>
    private const int EpochYear = 1970;

    /// <summary>Nullable nested record field.</summary>
    private const string Child = "child";

    /// <summary>Nested array field.</summary>
    private const string Tags = "tags";

    /// <summary>Nested map field.</summary>
    private const string Attributes = "attributes";

    /// <summary>Data schema with a nullable record, array elements, map values and logical date.</summary>
    private const string Schema = """
        {"type":"record","name":"Data","fields":[
          {"name":"child","type":["null",{"type":"record","name":"Details","fields":[
            {"name":"day","type":{"type":"int","logicalType":"date"}},
            {"name":"tags","type":{"type":"array","items":["null","string"]}},
            {"name":"attributes","type":{"type":"map","values":["null","int"]}}]}]},
          {"name":"label","type":["null","string"]}]}
        """;

    /// <summary>Reads nested values and optional nulls from a real Avro data file.</summary>
    /// <param name="codec">Avro object container codec.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(AvroCodec.None)]
    [Arguments(AvroCodec.Snappy)]
    [Arguments(AvroCodec.Zstandard)]
    public async Task ReadsNestedAvroData(AvroCodec codec)
    {
        var nested = new Dictionary<string, object?>
        {
            ["day"] = 1,
            [Tags] = new object?[] { "alpha", null },
            [Attributes] = new Dictionary<string, object?> { ["present"] = SampleValue, ["missing"] = null },
        };
        IReadOnlyDictionary<string, object?>[] input =
        [
            new Dictionary<string, object?> { [Child] = nested, [Label] = null },
            new Dictionary<string, object?> { [Child] = null, [Label] = "end" },
        ];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, input.ToAsyncEnumerable(), codec, CancellationToken.None);
        var files = await IcebergMixedFixture.FilesAsync(("nested.parquet", "AVRO", stream.ToArray(), input.Length));
        var rows = await IcebergMixedFixture.ReadAsync(files, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(input.Length);
        var child = (IReadOnlyDictionary<string, object?>)rows[0][Child]!;
        await Assert.That(child["day"]).IsEqualTo(new DateOnly(EpochYear, 1, 1).AddDays(1));
        var tags = (object?[])child[Tags]!;
        await Assert.That(tags.Length).IsEqualTo(PairSize);
        await Assert.That(tags[0]).IsEqualTo("alpha");
        await Assert.That(tags[1]).IsNull();
        var attributes = (IReadOnlyDictionary<string, object?>)child[Attributes]!;
        await Assert.That(attributes.Count).IsEqualTo(PairSize);
        await Assert.That(attributes["present"]).IsEqualTo(SampleValue);
        await Assert.That(attributes["missing"]).IsNull();
        await Assert.That(rows[0][Label]).IsNull();
        await Assert.That(rows[1][Child]).IsNull();
        await Assert.That(rows[1][Label]).IsEqualTo("end");
    }
}
