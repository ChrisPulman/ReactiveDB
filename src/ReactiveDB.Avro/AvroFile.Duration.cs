// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Converts the fixed-width Avro duration logical type.</summary>
public static partial class AvroFile
{
    /// <summary>Three unsigned 32-bit components occupy twelve bytes.</summary>
    private const int DurationBytes = 12;

    /// <summary>Offset of the third unsigned duration component.</summary>
    private const int DurationMillisecondsOffset = 8;

    /// <summary>Binds duration only for a twelve-byte fixed physical schema.</summary>
    /// <param name="kind">Physical schema kind.</param>
    /// <param name="size">Declared fixed width.</param>
    /// <returns>Strict duration conversion, or null for an invalid annotation.</returns>
    private static Logical? DurationLogical(string kind, int size) =>
        kind == "fixed" && size == DurationBytes
            ? CodecFor(static (source, token) => Fixed(source, DurationBytes, token), static value => DecodeDuration(value), EncodeDuration)
            : null;

    /// <summary>Decodes independent little-endian unsigned duration components.</summary>
    /// <param name="bytes">Validated twelve-byte physical fixed value.</param>
    /// <returns>The exact logical duration.</returns>
    private static AvroDuration DecodeDuration(byte[] bytes) =>
        new(
            BinaryPrimitives.ReadUInt32LittleEndian(bytes),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(sizeof(uint))),
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(DurationMillisecondsOffset)));

    /// <summary>Encodes a logical duration without normalizing its independent components.</summary>
    /// <param name="value">Logical duration.</param>
    /// <returns>Twelve physical bytes.</returns>
    /// <exception cref="InvalidDataException">The value is not a logical duration.</exception>
    private static byte[] EncodeDuration(object? value)
    {
        if (value is not AvroDuration duration)
        {
            throw new InvalidDataException("Avro duration requires an AvroDuration value.");
        }

        var bytes = new byte[DurationBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, duration.Months);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(sizeof(uint)), duration.Days);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(DurationMillisecondsOffset), duration.Milliseconds);
        return bytes;
    }
}
