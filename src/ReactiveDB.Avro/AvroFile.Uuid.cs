// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads and writes Apache Avro object container files without generated serializers.</summary>
public static partial class AvroFile
{
    /// <summary>Number of bytes in the fixed UUID representation.</summary>
    private const int UuidBytes = 16;

    /// <summary>Length of a canonical hyphenated UUID.</summary>
    private const int UuidTextLength = 36;

    /// <summary>Binds UUID conversions for supported physical representations.</summary>
    /// <param name="kind">Physical Avro type.</param>
    /// <param name="size">Fixed size, when applicable.</param>
    /// <returns>UUID conversion, or null for an invalid annotation.</returns>
    private static Logical? UuidLogical(string kind, int size) => kind switch
    {
        "string" => CodecFor(static (source, token) => Utf8.GetString(Bytes(source, token)), static value => DecodeUuidString(value), EncodeUuidString),
        "fixed" when size == UuidBytes => CodecFor(static (source, token) => Fixed(source, UuidBytes, token), static value => new Guid(value, bigEndian: true), EncodeUuidFixed),
        _ => null,
    };

    /// <summary>Decodes the canonical textual UUID representation.</summary>
    /// <param name="value">Physical string.</param>
    /// <returns>UUID value.</returns>
    /// <exception cref="InvalidDataException">The value is not a canonical UUID string.</exception>
    private static Guid DecodeUuidString(string value) => value.Length == UuidTextLength && Guid.TryParseExact(value, "D", out var uuid)
        ? uuid
        : throw new InvalidDataException("Invalid Avro UUID string.");

    /// <summary>Encodes a UUID as canonical text.</summary>
    /// <param name="value">Logical UUID.</param>
    /// <returns>Physical string.</returns>
    /// <exception cref="InvalidDataException">The value is not a UUID.</exception>
    private static string EncodeUuidString(object? value) => value is Guid uuid
        ? uuid.ToString("D")
        : throw new InvalidDataException("Avro UUID requires a Guid value.");

    /// <summary>Encodes a UUID as fixed bytes in network byte order.</summary>
    /// <param name="value">Logical UUID.</param>
    /// <returns>Physical bytes.</returns>
    /// <exception cref="InvalidDataException">The value is not a UUID.</exception>
    private static byte[] EncodeUuidFixed(object? value) => value is Guid uuid
        ? uuid.ToByteArray(bigEndian: true)
        : throw new InvalidDataException("Avro UUID requires a Guid value.");
}
