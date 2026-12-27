// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks that the work of an Iceberg variant is bounded by its size.</summary>
public sealed class IcebergVariantExpansionTests
{
    /// <summary>Object with two fields, one-byte identifiers and four-byte offsets.</summary>
    private const byte ObjectHeader = 0b0000_1110;

    /// <summary>One-byte integer value.</summary>
    private const byte IntegerHeader = 0b0000_1100;

    /// <summary>Length of the integer value.</summary>
    private const int IntegerSize = 2;

    /// <summary>Fields of each object.</summary>
    private const byte FieldCount = 2;

    /// <summary>Bits in one byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Metadata with the names a and b.</summary>
    private static readonly byte[] Metadata = [1, 2, 0, 1, 2, (byte)'a', (byte)'b'];

    /// <summary>Rejects nested objects whose two fields use the same bytes. Each level would double the decoded size.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RejectsSharedFieldValues()
    {
        const int levels = 22;
        byte[] value = [IntegerHeader, 1];
        for (var level = 0; level < levels; level++)
        {
            value = Pack(0, 0, value);
        }

        await Assert.That(() => Read(value)).Throws<FormatException>().WithMessageContaining("share a value");
    }

    /// <summary>Accepts fields in any order and rejects values that are cut by the next one or start outside the object.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task FieldValuesEndBeforeTheNext()
    {
        byte[] values = [IntegerHeader, 1, IntegerHeader, IntegerSize];

        var expected = Variant.Create(new Dictionary<string, object?> { ["a"] = (sbyte)IntegerSize, ["b"] = (sbyte)1 });

        await Assert.That(LakehouseFixture.Describe(Read(Pack(IntegerSize, 0, values)))).IsEqualTo(LakehouseFixture.Describe(expected));
        await Assert.That(() => Read(Pack(0, 1, values))).Throws<FormatException>();
        await Assert.That(() => Read(Pack(0, byte.MaxValue, values))).Throws<FormatException>();
    }

    /// <summary>Encodes an object with the fields a and b.</summary>
    /// <param name="first">Offset of a.</param>
    /// <param name="second">Offset of b.</param>
    /// <param name="values">Encoded values, shorter than 65536 bytes.</param>
    /// <returns>Encoded object.</returns>
    private static byte[] Pack(byte first, byte second, byte[] values) =>
        [ObjectHeader, FieldCount, 0, 1, first, 0, 0, 0, second, 0, 0, 0, (byte)values.Length, (byte)(values.Length >> BitsPerByte), 0, 0, .. values];

    /// <summary>Decodes a stored variant.</summary>
    /// <param name="value">Binary value.</param>
    /// <returns>The variant.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static object? Read(byte[] value) => IcebergVariant.Read(new Dictionary<string, object?> { ["metadata"] = Metadata, ["value"] = value });
}
