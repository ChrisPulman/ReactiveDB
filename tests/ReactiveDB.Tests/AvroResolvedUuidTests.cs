// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks reader UUID annotations after Avro schema resolution.</summary>
public sealed class AvroResolvedUuidTests
{
    /// <summary>UUID with distinct byte order.</summary>
    private const string UuidText = "00112233-4455-6677-8899-aabbccddeeff";

    /// <summary>UUID bytes in network order.</summary>
    private const string UuidHex = "00112233445566778899AABBCCDDEEFF";

    /// <summary>String-backed UUID reader schema.</summary>
    private const string StringUuid = """{"type":"string","logicalType":"uuid"}""";

    /// <summary>Fixed-backed UUID reader schema.</summary>
    private const string FixedUuid = """{"type":"fixed","name":"Uid","size":16,"logicalType":"uuid"}""";

    /// <summary>Physical fixed writer schema.</summary>
    private const string Fixed = """{"type":"fixed","name":"Uid","size":16}""";

    /// <summary>Applies the reader annotation to an unannotated writer value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StringReaderConvertsPhysicalValue()
    {
        var actual = await AvroLogicalResolutionFixture.ValueAsync("\"string\"", StringUuid, UuidText);
        await Assert.That(actual).IsEqualTo(Guid.Parse(UuidText));
    }

    /// <summary>Applies the reader annotation after bytes-to-string promotion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PromotedBytesConvertToUuid()
    {
        var actual = await AvroLogicalResolutionFixture.ValueAsync("\"bytes\"", StringUuid, "00112233-4455-6677-8899-aabbccddeeff"u8.ToArray());
        await Assert.That(actual).IsEqualTo(Guid.Parse(UuidText));
    }

    /// <summary>Rejects a promoted string that is not a canonical UUID.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidPromotedUuidIsRejected() =>
        await Assert.That(static async () => await AvroLogicalResolutionFixture.ValueAsync("\"bytes\"", StringUuid, "not-a-uuid"u8.ToArray()))
            .Throws<InvalidDataException>();

    /// <summary>Converts fixed bytes using network byte order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FixedReaderConvertsPhysicalValue()
    {
        var actual = await AvroLogicalResolutionFixture.ValueAsync(Fixed, FixedUuid, Convert.FromHexString(UuidHex));
        await Assert.That(actual).IsEqualTo(Guid.Parse(UuidText));
    }

    /// <summary>Writer UUID annotations do not convert an unannotated reader value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WriterAnnotationDoesNotControlReader()
    {
        const string invalidUuid = "plain text";
        var actual = await AvroLogicalResolutionFixture.ValueAsync(StringUuid, "\"string\"", invalidUuid);
        await Assert.That(actual).IsEqualTo(invalidUuid);
    }

    /// <summary>Converts a reader-only string default.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StringDefaultConvertsToUuid()
    {
        var actual = await AvroLogicalResolutionFixture.DefaultAsync(StringUuid, $"\"{UuidText}\"");
        await Assert.That(actual).IsEqualTo(Guid.Parse(UuidText));
    }

    /// <summary>Converts a reader-only fixed default using network byte order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FixedDefaultConvertsToUuid()
    {
        const string json = "\"\\u0000\\u0011\\u0022\\u0033\\u0044\\u0055\\u0066\\u0077\\u0088\\u0099\\u00aa\\u00bb\\u00cc\\u00dd\\u00ee\\u00ff\"";
        var actual = await AvroLogicalResolutionFixture.DefaultAsync(FixedUuid, json);
        await Assert.That(actual).IsEqualTo(Guid.Parse(UuidText));
    }

    /// <summary>Rejects a malformed UUID reader default.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidStringDefaultIsRejected() =>
        await Assert.That(static async () => await AvroLogicalResolutionFixture.DefaultAsync(StringUuid, "\"not-a-uuid\""))
            .Throws<InvalidDataException>();

    /// <summary>Ignores an incompatible UUID annotation on a fixed value of the wrong width.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrongWidthAnnotationRemainsPhysical()
    {
        const string writer = """{"type":"fixed","name":"ShortUid","size":3}""";
        const string reader = """{"type":"fixed","name":"ShortUid","size":3,"logicalType":"uuid"}""";
        var actual = await AvroLogicalResolutionFixture.ValueAsync(writer, reader, Convert.FromHexString("010203"));
        await Assert.That(actual).IsTypeOf<byte[]>();
        await Assert.That(Convert.ToHexString((byte[])actual!)).IsEqualTo("010203");
    }
}
