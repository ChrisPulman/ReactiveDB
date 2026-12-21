// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks tagged variant storage and rejection of corrupted payloads.</summary>
public sealed class SqlVariantStorageTests
{
    /// <summary>Preserves nested values and scalar CLR types through storage.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTripNestedValues()
    {
        const byte small = 7;
        const long large = 42;
        var original = Variant.Create(new Dictionary<string, object?>
        {
            ["z"] = new object?[] { null, true, small, large, "quoted\"text" },
            ["a"] = new Dictionary<string, object?> { ["empty"] = Array.Empty<object?>() },
        });
        var restored = RoundTrip(original);
        var fields = (IReadOnlyDictionary<string, object?>)restored.Value!;
        var items = (IReadOnlyList<object?>)fields["z"]!;
        await Assert.That(restored.Type).IsEqualTo("OBJECT");
        await Assert.That(string.Join(",", fields.Keys)).IsEqualTo("a,z");
        await Assert.That(items[0]).IsNull();
        await Assert.That(items[1] is true).IsTrue();
        await Assert.That(items[2] is byte).IsTrue();
        await Assert.That(items[2]).IsEqualTo(small);
        await Assert.That(items[3] is long).IsTrue();
        await Assert.That(items[3]).IsEqualTo(large);
        await Assert.That(items[4]).IsEqualTo("quoted\"text");
        await Assert.That(restored.ToString()).IsEqualTo(original.ToString());
    }

    /// <summary>Preserves a variant null distinct from a missing envelope.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RoundTripNull()
    {
        var restored = RoundTrip(Variant.Create(null));
        await Assert.That(restored.Type).IsEqualTo("VARIANT_NULL");
        await Assert.That(restored.Value).IsNull();
    }

    /// <summary>Rejects a stored node beyond the supported recursion bound.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsExcessiveDepth()
    {
        const int excessiveDepth = 33;
        var node = "[\"INT32\",\"1\"]";
        for (var index = 0; index < excessiveDepth; index++)
        {
            node = $"[\"ARRAY\",{node}]";
        }

        using var document = JsonDocument.Parse($"{{\"\\u0000variant\":1,\"value\":{node}}}");
        await Assert.That(() => SqlVariantStorage.Read(document.RootElement)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid envelopes, node tags, shapes, and leaf encodings.</summary>
    /// <param name="json">Corrupted stored JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("null")]
    [Arguments("{}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"OBJECT\",\"a\"]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"OBJECT\",\"a\",[\"INT32\",\"1\"],\"a\",[\"INT32\",\"2\"]]}")]
    [Arguments("{\"\\u0000variant\":1.1,\"value\":[\"INT32\",\"1\"]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"INT32\",1]}")]
    [Arguments("{\"\\u0000variant\":2,\"value\":[\"VARIANT_NULL\",null]}")]
    [Arguments("{\"\\u0000variant\":\"1\",\"value\":[\"VARIANT_NULL\",null]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":null}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"INT32\"]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[1,\"2\"]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"UNKNOWN\",\"x\"]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"INT32\",\"invalid\"]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"OBJECT\",[]]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"ARRAY\",{}]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"VARIANT_NULL\",\"null\"]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"OBJECT\",{\"x\":[\"VARIANT_NULL\",null],\"x\":[\"VARIANT_NULL\",null]}]}")]
    [Arguments("{\"\\u0000variant\":1,\"value\":[\"VARIANT_NULL\",null],\"extra\":true}")]
    public async Task RejectsCorruption(string json)
    {
        using var document = JsonDocument.Parse(json);
        await Assert.That(() => SqlVariantStorage.Read(document.RootElement)).Throws<InvalidDataException>();
    }

    /// <summary>Serializes and reads a variant without reflection-based serialization.</summary>
    /// <param name="value">Value to persist.</param>
    /// <returns>The decoded value.</returns>
    private static Variant RoundTrip(Variant value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            SqlVariantStorage.Write(writer, value);
        }

        using var document = JsonDocument.Parse(stream.ToArray());
        return SqlVariantStorage.Read(document.RootElement);
    }
}
