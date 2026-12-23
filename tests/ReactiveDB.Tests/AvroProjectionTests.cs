// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies projections through collection and union boundaries.</summary>
public sealed class AvroProjectionTests
{
    /// <summary>Record without projected fields.</summary>
    private const string Empty = """{"type":"record","name":"sample","fields":[]}""";

    /// <summary>One integer array item.</summary>
    private static readonly object?[] Items = [1];

    /// <summary>Validates discarded UTF-8 directly against the block.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidatesDiscardedText()
    {
        const string text = "\"string\"";
        const byte invalid = 255;
        const byte length = 2;
        await using var broken = AvroFixture.Open(text, [length, invalid]);
        await Assert.That(async () => await AvroFile.ReadResolvedAsync(broken, Empty).SingleAsync()).Throws<System.Text.DecoderFallbackException>();
        await using var truncated = AvroFixture.Open(text, [length]);
        await Assert.That(async () => await AvroFile.ReadResolvedAsync(truncated, Empty).SingleAsync()).Throws<EndOfStreamException>();
        await using var valid = AvroFixture.Open(text, [length, 1]);
        var row = await AvroFile.ReadResolvedAsync(valid, Empty).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(0);
    }

    /// <summary>Resolves an array through a tagged reader union.</summary>
    /// <param name="writer">Array item type.</param>
    /// <param name="reader">Reader item type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""["null","int"]""", "\"long\"")]
    [Arguments("\"int\"", """["null","long"]""")]
    public async Task NestedUnion(string writer, string reader)
    {
        var source = $$"""{"type":"array","items":{{writer}}}""";
        var target = $$"""["string",{"type":"array","items":{{reader}}}]""";
        var result = await AvroResolutionFixture.ValueAsync(source, target, Items);
        var union = (AvroUnion)result!;
        await Assert.That(((object?[])union.Value!)[0]).IsEqualTo(1L);
    }

    /// <summary>Matches a named alias inside a union without a namespace.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnqualifiedAlias()
    {
        const string writer = """{"type":"enum","name":"Old","symbols":["A"]}""";
        const string reader = """["null",{"type":"enum","name":"New","aliases":["Old"],"symbols":["A"]}]""";
        var result = await AvroResolutionFixture.ValueAsync(writer, reader, "A");
        await Assert.That(result).IsEqualTo("A");
    }

    /// <summary>Rejects a field that consumes two writer columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OverlappingAliases()
    {
        const string writer = """{"type":"record","name":"Data","fields":[{"name":"x","type":"int"},{"name":"y","type":"int"}]}""";
        const string reader = """{"type":"record","name":"Data","fields":[{"name":"x","type":"int","aliases":["y"]}]}""";
        var row = new Dictionary<string, object?> { ["x"] = 1, ["y"] = 1 };
        await Assert.That(async () => await AvroResolutionFixture.ResolveAsync(writer, reader, row)).Throws<InvalidDataException>();
    }
}
