// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks identity and resolution of Avro named references.</summary>
public sealed class AvroReferenceIdentityTests
{
    /// <summary>Nested value field name.</summary>
    private const string ValueName = "value";

    /// <summary>Primitive field name.</summary>
    private const string PrimitiveName = "primitive";

    /// <summary>Value written through the short reference.</summary>
    private const int ShortValue = 2;

    /// <summary>Value written through the object reference.</summary>
    private const int ObjectValue = 3;

    /// <summary>Numeric primitive fixture value.</summary>
    private const byte PrimitiveNumber = 4;

    /// <summary>Resolves short and object references to records named after complex type keywords.</summary>
    /// <param name="name">Record name that is also a schema keyword.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("record")]
    [Arguments("map")]
    [Arguments("array")]
    public async Task ResolvesComplexKeywordNames(string name)
    {
        var schema = $$$"""
            {"type":"record","name":"Root","namespace":"prefix","fields":[
              {"name":"defined","type":{"type":"record","name":"{{{name}}}","fields":[{"name":"value","type":"int"}]}},
              {"name":"short","type":"{{{name}}}"},
              {"name":"object","type":{"type":"prefix.{{{name}}}"}}
            ]}
            """;

        await CheckRoundTrip(schema);
    }

    /// <summary>Distinguishes primitive types from records with the same simple name in a namespace.</summary>
    /// <param name="name">Primitive type name used as a record's simple name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("null")]
    [Arguments("boolean")]
    [Arguments("int")]
    [Arguments("long")]
    [Arguments("float")]
    [Arguments("double")]
    [Arguments("bytes")]
    [Arguments("string")]
    public async Task ResolvesNamespacedPrimitiveNames(string name)
    {
        var schema = $$$"""
            {"type":"record","name":"Root","namespace":"prefix","fields":[
              {"name":"defined","type":{"type":"record","name":"prefix.{{{name}}}","fields":[{"name":"value","type":"int"}]}},
              {"name":"short","type":"prefix.{{{name}}}"},
              {"name":"object","type":{"type":"prefix.{{{name}}}"}},
              {"name":"primitive","type":"{{{name}}}"}
            ]}
            """;

        await CheckRoundTrip(schema, name);
    }

    /// <summary>Writes and reads distinct values through each reference form.</summary>
    /// <param name="schema">Schema to exercise.</param>
    /// <param name="primitive">Primitive type included in the fixture, or null to omit the field.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRoundTrip(string schema, string? primitive = null)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, Records(primitive));
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        var defined = (IReadOnlyDictionary<string, object?>)rows[0]["defined"]!;
        var shortReference = (IReadOnlyDictionary<string, object?>)rows[0]["short"]!;
        var objectReference = (IReadOnlyDictionary<string, object?>)rows[0]["object"]!;
        await Assert.That(defined[ValueName]).IsEqualTo(1);
        await Assert.That(shortReference[ValueName]).IsEqualTo(ShortValue);
        await Assert.That(objectReference[ValueName]).IsEqualTo(ObjectValue);
        if (primitive is not null)
        {
            if (primitive == "bytes")
            {
                var bytes = (byte[])rows[0][PrimitiveName]!;
                await Assert.That(bytes.Length).IsEqualTo(1);
                await Assert.That(bytes[0]).IsEqualTo(PrimitiveNumber);
            }
            else
            {
                await Assert.That(rows[0][PrimitiveName]).IsEqualTo(PrimitiveValue(primitive));
            }
        }
    }

    /// <summary>Provides one record with independently identifiable nested values.</summary>
    /// <param name="primitive">Primitive type to include, or null to omit the field.</param>
    /// <returns>Fixture records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(string? primitive)
    {
        await Task.CompletedTask;
        var row = new Dictionary<string, object?>
        {
            ["defined"] = new Dictionary<string, object?> { [ValueName] = 1 },
            ["short"] = new Dictionary<string, object?> { [ValueName] = ShortValue },
            ["object"] = new Dictionary<string, object?> { [ValueName] = ObjectValue },
        };
        if (primitive is not null)
        {
            row[PrimitiveName] = PrimitiveValue(primitive);
        }

        yield return row;
    }

    /// <summary>Provides a value for each primitive schema.</summary>
    /// <param name="name">Primitive schema name.</param>
    /// <returns>A matching value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The primitive type is not supported by the fixture.</exception>
    private static object? PrimitiveValue(string name) => name switch
    {
        "null" => null,
        "boolean" => true,
        "int" => (int)PrimitiveNumber,
        "long" => (long)PrimitiveNumber,
        "float" => (float)PrimitiveNumber,
        "double" => (double)PrimitiveNumber,
        "bytes" => new byte[] { PrimitiveNumber },
        "string" => "four",
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
}
