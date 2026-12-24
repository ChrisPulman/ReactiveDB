// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks optional ORC type parameters and attributes on the wire.</summary>
public sealed class OrcTypeMetadataTests
{
    /// <summary>Physical type index of the fixture's scalar child.</summary>
    private const int ChildType = 1;

    /// <summary>Maximum-length protobuf field.</summary>
    private const int MaximumLengthField = 4;

    /// <summary>Decimal precision protobuf field.</summary>
    private const int PrecisionField = 5;

    /// <summary>Decimal scale protobuf field.</summary>
    private const int ScaleField = 6;

    /// <summary>Repeated attribute protobuf field.</summary>
    private const int AttributeField = 7;

    /// <summary>Attribute key protobuf field.</summary>
    private const int KeyField = 1;

    /// <summary>Attribute value protobuf field.</summary>
    private const int ValueField = 2;

    /// <summary>Value just beyond the range of an unsigned 32-bit integer.</summary>
    private const ulong Overflow = (ulong)uint.MaxValue + 1;

    /// <summary>Fixture maximum length.</summary>
    private const uint MaximumLength = 20;

    /// <summary>Fixture decimal precision.</summary>
    private const uint Precision = 18;

    /// <summary>Fixture decimal scale.</summary>
    private const uint Scale = 2;

    /// <summary>Number of attributes in the complete fixture.</summary>
    private const int AttributeCount = 2;

    /// <summary>First attribute key.</summary>
    private const string FirstKey = "alpha";

    /// <summary>Second attribute key.</summary>
    private const string SecondKey = "beta";

    /// <summary>First attribute value.</summary>
    private const string FirstValue = "one";

    /// <summary>Unicode attribute value.</summary>
    private const string SecondValue = "éclair";

    /// <summary>Reads present optional values and multiple UTF-8 attributes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsOptionalTypeFields()
    {
        byte[] fields =
        [
            .. OrcMetadataFixture.Int(MaximumLengthField, MaximumLength),
            .. OrcMetadataFixture.Int(PrecisionField, Precision),
            .. OrcMetadataFixture.Int(ScaleField, Scale),
            .. Attribute(FirstKey, FirstValue),
            .. Attribute(SecondKey, SecondValue),
        ];
        var type = OrcMetadataFixture.Read(column: fields).Types[ChildType];
        await Assert.That(type.MaximumLength).IsEqualTo((uint?)MaximumLength);
        await Assert.That(type.Precision).IsEqualTo((uint?)Precision);
        await Assert.That(type.Scale).IsEqualTo((uint?)Scale);
        await Assert.That(type.Attributes.Count).IsEqualTo(AttributeCount);
        await Assert.That(type.Attributes[FirstKey]).IsEqualTo(FirstValue);
        await Assert.That(type.Attributes[SecondKey]).IsEqualTo(SecondValue);
    }

    /// <summary>Leaves absent optional values null and attributes empty.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AbsentFieldsRemainAbsent()
    {
        var type = OrcMetadataFixture.Read().Types[ChildType];
        await Assert.That(type.MaximumLength).IsNull();
        await Assert.That(type.Precision).IsNull();
        await Assert.That(type.Scale).IsNull();
        await Assert.That(type.Attributes.Count).IsEqualTo(0);
    }

    /// <summary>Rejects values outside the unsigned 32-bit range.</summary>
    /// <param name="field">Optional integer field number.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(MaximumLengthField)]
    [Arguments(PrecisionField)]
    [Arguments(ScaleField)]
    public async Task RejectsUnsignedOverflow(int field)
    {
        var data = OrcMetadataFixture.Int(field, Overflow);
        await Assert.That(() => OrcMetadataFixture.Read(column: data)).Throws<FormatException>();
    }

    /// <summary>Rejects length-delimited encodings of integer fields.</summary>
    /// <param name="field">Optional integer field number.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(MaximumLengthField)]
    [Arguments(PrecisionField)]
    [Arguments(ScaleField)]
    public async Task RejectsWrongIntegerWireType(int field)
    {
        var data = OrcMetadataFixture.Blob(field, []);
        await Assert.That(() => OrcMetadataFixture.Read(column: data)).Throws<FormatException>();
    }

    /// <summary>Rejects an attribute encoded with a scalar wire type.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsWrongAttributeWireType()
    {
        var data = OrcMetadataFixture.Int(AttributeField, 0);
        await Assert.That(() => OrcMetadataFixture.Read(column: data)).Throws<FormatException>();
    }

    /// <summary>Rejects a scalar encoding of an attribute key or value.</summary>
    /// <param name="field">The entry field with the wrong wire type.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(KeyField)]
    [Arguments(ValueField)]
    public async Task RejectsWrongEntryWireType(int field)
    {
        byte[] entry =
        [
            .. OrcMetadataFixture.Text(KeyField, FirstKey),
            .. OrcMetadataFixture.Text(ValueField, FirstValue),
            .. OrcMetadataFixture.Int(field, 1),
        ];
        var data = OrcMetadataFixture.Blob(AttributeField, entry);
        await Assert.That(() => OrcMetadataFixture.Read(column: data)).Throws<FormatException>();
    }

    /// <summary>Rejects missing key or value in an attribute entry.</summary>
    /// <param name="presentField">The sole entry field that is present.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(KeyField)]
    [Arguments(ValueField)]
    public async Task RejectsIncompleteAttribute(int presentField)
    {
        var data = OrcMetadataFixture.Blob(AttributeField, OrcMetadataFixture.Text(presentField, FirstValue));
        await Assert.That(() => OrcMetadataFixture.Read(column: data)).Throws<FormatException>();
    }

    /// <summary>Rejects duplicate attribute keys rather than silently overwriting values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDuplicateKeys()
    {
        byte[] data = [.. Attribute(FirstKey, FirstValue), .. Attribute(FirstKey, SecondValue)];
        await Assert.That(() => OrcMetadataFixture.Read(column: data)).Throws<FormatException>();
    }

    /// <summary>Encodes one type attribute.</summary>
    /// <param name="key">Attribute key.</param>
    /// <param name="value">Attribute value.</param>
    /// <returns>Length-delimited protobuf field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] Attribute(string key, string value) =>
        OrcMetadataFixture.Blob(AttributeField, [.. OrcMetadataFixture.Text(KeyField, key), .. OrcMetadataFixture.Text(ValueField, value)]);
}
