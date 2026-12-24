// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.OrcMetadataFixture;

namespace ReactiveDB.Tests;

/// <summary>Checks ORC footer user metadata entries.</summary>
public sealed class OrcUserMetadataTests
{
    /// <summary>Footer user metadata field.</summary>
    private const int MetadataField = 5;

    /// <summary>User metadata value field.</summary>
    private const int ValueField = 2;

    /// <summary>Expected number of distinct metadata entries.</summary>
    private const int EntryCount = 3;

    /// <summary>Scenario for a missing name.</summary>
    private const int MissingName = 2;

    /// <summary>Scenario for a missing value.</summary>
    private const int MissingValue = 3;

    /// <summary>Scenario for an invalid metadata wire type.</summary>
    private const int OuterWire = 4;

    /// <summary>Scenario for an invalid name wire type.</summary>
    private const int NameWire = 5;

    /// <summary>Scenario for an invalid value wire type.</summary>
    private const int ValueWire = 6;

    /// <summary>Metadata key used in malformed fixtures.</summary>
    private const string KeyName = "key";

    /// <summary>Reads distinct case-sensitive keys and preserves empty names and bytes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesNamesAndBinaryValues()
    {
        byte[] footer =
        [
            .. Entry("Owner", [0x00, 0xff]),
            .. Entry("owner", [0x01, 0x02, 0x03]),
            .. Entry(string.Empty, []),
        ];
        var metadata = Read(footer: footer);
        await Assert.That(metadata.UserMetadata.Count).IsEqualTo(EntryCount);
        await Assert.That(Convert.ToHexString(metadata.UserMetadata["Owner"].Span)).IsEqualTo("00FF");
        await Assert.That(Convert.ToHexString(metadata.UserMetadata["owner"].Span)).IsEqualTo("010203");
        await Assert.That(metadata.UserMetadata[string.Empty].Length).IsEqualTo(0);
        await Assert.That(Read().UserMetadata.Count).IsEqualTo(0);
    }

    /// <summary>Repeated singular entry fields use the last value under protobuf semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepeatedFieldsUseLastValue()
    {
        const int extension = 25;
        byte[] entry = [.. Text(1, "old"), .. Int(extension, 1), .. Text(1, "final"), .. Blob(ValueField, [1]), .. Blob(extension, []), .. Blob(ValueField, [0xff])];
        var metadata = Read(footer: Blob(MetadataField, entry));
        await Assert.That(metadata.UserMetadata.Count).IsEqualTo(1);
        await Assert.That(metadata.UserMetadata.ContainsKey("old")).IsFalse();
        await Assert.That(Convert.ToHexString(metadata.UserMetadata["final"].Span)).IsEqualTo("FF");
    }

    /// <summary>Rejects duplicate map keys, missing fields and incompatible wire types.</summary>
    /// <param name="scenario">Malformed metadata scenario.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(MissingName)]
    [Arguments(MissingValue)]
    [Arguments(OuterWire)]
    [Arguments(NameWire)]
    [Arguments(ValueWire)]
    public async Task RejectsMalformedEntries(int scenario)
    {
        var footer = scenario switch
        {
            0 => [.. Entry(KeyName, [1]), .. Entry(KeyName, [ValueField])],
            1 => Blob(MetadataField, []),
            MissingName => Blob(MetadataField, Blob(ValueField, [1])),
            MissingValue => Blob(MetadataField, Text(1, KeyName)),
            OuterWire => Int(MetadataField, 1),
            NameWire => Blob(MetadataField, [.. Int(1, 1), .. Blob(ValueField, [1])]),
            _ => Blob(MetadataField, [.. Text(1, KeyName), .. Int(ValueField, 1)]),
        };
        await Assert.That(() => Read(footer: footer)).Throws<FormatException>();
    }

    /// <summary>Encodes a single footer metadata entry.</summary>
    /// <param name="key">Metadata name.</param>
    /// <param name="value">Opaque value bytes.</param>
    /// <returns>Encoded footer field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] Entry(string key, byte[] value) => Blob(MetadataField, [.. Text(1, key), .. Blob(ValueField, value)]);
}
