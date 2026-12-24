// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises schema matching independently of the container writer.</summary>
public sealed class AvroResolutionWireTests
{
    /// <summary>Checks unqualified names across namespaces, including fixed union selection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MatchesShortNames()
    {
        const byte key = 42;
        const string writer = """{"type":"fixed","name":"old.Key","size":1}""";
        const string reader = """
            {"type":"record","name":"new.sample","fields":[{"name":"v","type":[
                {"type":"fixed","name":"new.Other","size":2},
                {"type":"fixed","name":"new.Key","size":1},
                "null"]}]}
            """;
        await using var source = AvroFixture.Open(writer, [key]);
        var row = await AvroFile.ReadResolvedAsync(source, reader).SingleAsync();
        var union = (AvroUnion)row["v"]!;
        await Assert.That(union.BranchIndex).IsEqualTo(1);
        await Assert.That(((byte[])union.Value!)[0]).IsEqualTo(key);
    }

    /// <summary>Rejects malformed wire values even when projection drops a field.</summary>
    /// <param name="writer">Encoded field type.</param>
    /// <param name="reader">Target schema.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\"boolean\"", """{"type":"record","name":"sample","fields":[]}""")]
    [Arguments("""["int","null"]""", """{"type":"record","name":"sample","fields":[{"name":"v","type":"long"}]}""")]
    [Arguments("\"int\"", "\"long\"")]
    [Arguments("\"int\"", """{"type":"record","name":"sample","fields":[{"name":"v","type":"int","aliases":3}]}""")]
    [Arguments("\"int\"", """{"type":"record","name":"sample","fields":[{"name":"v","type":"int","aliases":[false]}]}""")]
    [Arguments("\"int\"", """{"type":"record","name":"sample","fields":[{"name":"v","type":"int","aliases":["v"]}]}""")]
    [Arguments("\"int\"", """{"type":"record","name":"sample","fields":[{"name":"x","type":"int","aliases":["v"]},{"name":"v","type":"int"}]}""")]
    public async Task RejectsInvalidInputs(string writer, string reader)
    {
        const byte invalid = 4;
        await using var source = AvroFixture.Open(writer, [invalid]);
        await Assert.That(async () => await AvroFile.ReadResolvedAsync(source, reader).SingleAsync()).Throws<InvalidDataException>();
    }
}
