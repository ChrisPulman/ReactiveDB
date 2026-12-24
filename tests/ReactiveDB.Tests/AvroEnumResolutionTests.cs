// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks enum symbol resolution and reader defaults.</summary>
public sealed class AvroEnumResolutionTests
{
    /// <summary>Writer enum with three symbols.</summary>
    private const string Writer = """{"type":"enum","name":"Color","namespace":"sample","symbols":["RED","BLUE","GREEN"]}""";

    /// <summary>Reader with reordered symbols and a fallback for missing writer symbols.</summary>
    private const string Reader = """{"type":"enum","name":"Color","namespace":"sample","symbols":["GREEN","RED","blue","UNKNOWN"],"default":"UNKNOWN"}""";

    /// <summary>Reader whose enum has no fallback.</summary>
    private const string NoDefault = """{"type":"enum","name":"Color","namespace":"sample","symbols":["GREEN","RED"]}""";

    /// <summary>Resolves by symbol name, not ordinal, and uses the fallback for a missing symbol.</summary>
    /// <param name="symbol">Writer symbol.</param>
    /// <param name="expected">Resolved reader symbol.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("RED", "RED")]
    [Arguments("GREEN", "GREEN")]
    [Arguments("BLUE", "UNKNOWN")]
    public async Task ResolvesSymbolOrDefault(string symbol, string expected)
    {
        var value = await AvroResolutionFixture.ValueAsync(Writer, Reader, symbol);
        await Assert.That(value).IsEqualTo(expected);
    }

    /// <summary>Rejects a missing symbol without a reader default, but accepts a present one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MissingSymbolWithoutDefaultFails()
    {
        var value = await AvroResolutionFixture.ValueAsync(Writer, NoDefault, "GREEN");
        await Assert.That(value).IsEqualTo("GREEN");
        await Assert.That(static async () => await AvroResolutionFixture.ValueAsync(Writer, NoDefault, "BLUE")).Throws<InvalidDataException>();
    }

    /// <summary>Rejects reader enum defaults that are not declared symbols.</summary>
    /// <param name="reader">Reader enum schema.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("""{"type":"enum","name":"Color","namespace":"sample","symbols":["RED"],"default":"MISSING"}""")]
    [Arguments("""{"type":"enum","name":"Color","namespace":"sample","symbols":["RED"],"default":""}""")]
    [Arguments("""{"type":"enum","name":"Color","namespace":"sample","symbols":["RED"],"default":1}""")]
    public async Task InvalidReaderDefaultFails(string reader) =>
        await Assert.That(async () => await AvroResolutionFixture.ValueAsync(Writer, reader, "BLUE")).Throws<InvalidDataException>();

    /// <summary>Rejects an enum with a different short name even when it contains the symbol.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DifferentShortNameFails()
    {
        const string reader = """{"type":"enum","name":"Tint","namespace":"other","symbols":["RED"],"default":"RED"}""";
        await Assert.That(static async () => await AvroResolutionFixture.ValueAsync(Writer, reader, "RED")).Throws<InvalidDataException>();
    }
}
