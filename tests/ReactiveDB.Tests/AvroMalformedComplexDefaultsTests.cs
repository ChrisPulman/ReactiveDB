// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed nested Avro reader defaults.</summary>
public sealed class AvroMalformedComplexDefaultsTests
{
    /// <summary>Rejects incompatible collection, record and union defaults.</summary>
    /// <param name="fieldType">Reader field schema JSON.</param>
    /// <param name="defaultValue">Reader field default JSON.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""{"type":"array","items":"int"}""", """[1,"bad"]""")]
    [Arguments("""{"type":"array","items":"int"}""", "{}")]
    [Arguments("""{"type":"map","values":"boolean"}""", """{"x":7}""")]
    [Arguments("""{"type":"map","values":"int"}""", """{"x":1,"x":2}""")]
    [Arguments("""{"type":"record","name":"Nested","fields":[{"name":"a","type":"int"}]}""", "{}")]
    [Arguments("""["int","boolean"]""", "\"bad\"")]
    [Arguments("""{"type":"map","values":"int"}""", "[]")]
    [Arguments("""{"type":"record","name":"Nested","fields":[]}""", """{"x":1}""")]
    [Arguments("""{"type":"record","name":"Nested","fields":[]}""", """{"x":1,"x":2}""")]
    public async Task RejectsInvalidDefaults(string fieldType, string defaultValue)
    {
        const string writer = """{"type":"record","name":"Data","fields":[]}""";
        var reader = $$"""{"type":"record","name":"Data","fields":[{"name":"added","type":{{fieldType}},"default":{{defaultValue}}}]}""";
        await Assert.That(async () => await AvroResolutionFixture.ResolveAsync(writer, reader, new Dictionary<string, object?>()))
            .Throws<InvalidDataException>();
    }

    /// <summary>Recursive missing-field defaults fail rather than expanding indefinitely.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsRecursiveDefaultExpansion()
    {
        const string writer = """{"type":"record","name":"Data","fields":[]}""";
        const string reader = """
            {"type":"record","name":"Data","fields":[
              {"name":"added","type":{"type":"record","name":"Node","fields":[
                {"name":"next","type":["null","Node"],"default":{}}
              ]},"default":{}}
            ]}
            """;
        await Assert.That(static async () => await AvroResolutionFixture.ResolveAsync(writer, reader, new Dictionary<string, object?>()))
            .Throws<InvalidDataException>();
    }
}
