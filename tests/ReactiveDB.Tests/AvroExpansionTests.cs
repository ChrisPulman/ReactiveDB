// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Bounds schema-driven expansion independent of the encoded block size.</summary>
public sealed class AvroExpansionTests
{
    /// <summary>Expands missing values through nested record defaults.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsAmplifiedDefaults()
    {
        const int count = 1000;
        const string writer = """{"type":"record","name":"Data","fields":[]}""";
        var items = string.Join(',', Enumerable.Repeat("{}", count));
        var values = string.Join(',', Enumerable.Repeat("null", count));
        var reader = $$"""
            {"type":"record","name":"Data","fields":[
              {"name":"groups","type":{"type":"array","items":{
                "type":"record","name":"Group","fields":[
                  {"name":"values","type":{"type":"array","items":"null"},"default":[{{values}}]}
                ]}
              },"default":[{{items}}]}
            ]}
            """;
        await Assert.That(async () => await AvroResolutionFixture.ResolveAsync(writer, reader, new Dictionary<string, object?>()))
            .Throws<InvalidDataException>();
    }
}
