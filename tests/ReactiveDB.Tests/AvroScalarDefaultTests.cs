// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks defaults for reader-only Avro scalar fields.</summary>
public sealed class AvroScalarDefaultTests
{
    /// <summary>Writer record containing only the shared field.</summary>
    private const string Writer = """
        {"type":"record","name":"Data","fields":[{"name":"id","type":"int"}]}
        """;

    /// <summary>Reader adds every primitive along with fixed and enum defaults.</summary>
    private const string Reader = """
        {"type":"record","name":"Data","fields":[
          {"name":"id","type":"int"},
          {"name":"nothing","type":"null","default":null},
          {"name":"flag","type":"boolean","default":true},
          {"name":"small","type":"int","default":-2147483648},
          {"name":"large","type":"long","default":9223372036854775807},
          {"name":"single","type":"float","default":1.5},
          {"name":"double","type":"double","default":-2.25},
          {"name":"bytes","type":"bytes","default":"\u0000\u00ff"},
          {"name":"text","type":"string","default":"café 😀"},
          {"name":"fixed","type":{"type":"fixed","name":"FixedTwo","size":2},"default":"\u00a5\u0000"},
          {"name":"enum","type":{"type":"enum","name":"Choice","symbols":["RED","BLUE"]},"default":"BLUE"}
        ]}
        """;

    /// <summary>Materializes each default in the reader's physical CLR type and retains the writer field.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReaderOnlyFields_MaterializeScalarDefaults()
    {
        const int id = 9;
        const float single = 1.5F;
        const double doubleValue = -2.25D;
        IReadOnlyDictionary<string, object?> input = new Dictionary<string, object?> { ["id"] = id };
        var row = await AvroResolutionFixture.ResolveAsync(Writer, Reader, input);
        await Assert.That(row["id"]).IsEqualTo(id);
        await Assert.That(row["nothing"]).IsNull();
        await Assert.That((bool)row["flag"]!).IsTrue();
        await Assert.That(row["small"]).IsEqualTo(int.MinValue);
        await Assert.That(row["large"]).IsEqualTo(long.MaxValue);
        await Assert.That(row["single"]).IsEqualTo(single);
        await Assert.That(row["double"]).IsEqualTo(doubleValue);
        await Assert.That(Convert.ToHexString((byte[])row["bytes"]!)).IsEqualTo("00FF");
        await Assert.That(row["text"]).IsEqualTo("café 😀");
        await Assert.That(Convert.ToHexString((byte[])row["fixed"]!)).IsEqualTo("A500");
        await Assert.That(row["enum"]).IsEqualTo("BLUE");
    }
}
