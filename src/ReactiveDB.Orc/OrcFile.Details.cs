// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Fields = System.Collections.Generic.Dictionary<int, System.Collections.Generic.List<object>>;

namespace ReactiveDB;

/// <summary>Parses optional metadata without assigning defaults to missing values.</summary>
public static partial class OrcFile
{
    /// <summary>Statistics in the file footer or attributes in a type.</summary>
    private const int SeventhField = 7;

    /// <summary>Row index stride in the file footer.</summary>
    private const int EighthField = 8;

    /// <summary>Writer identifier in the file footer.</summary>
    private const int NinthField = 9;

    /// <summary>Calendar in the file footer.</summary>
    private const int EleventhField = 11;

    /// <summary>Software version in the file footer.</summary>
    private const int TwelfthField = 12;

    /// <summary>Reads application metadata or schema attributes with ordinal names.</summary>
    /// <typeparam name="T">Decoded value.</typeparam>
    /// <param name="fields">Parent message.</param>
    /// <param name="field">Repeated entry field.</param>
    /// <param name="decode">Value materializer.</param>
    /// <returns>Immutable dictionary view.</returns>
    /// <exception cref="FormatException">Malformed or duplicate entry.</exception>
    private static ReadOnlyDictionary<string, T> MetadataMap<T>(Fields fields, int field, Func<ReadOnlyMemory<byte>, T> decode)
    {
        if (!fields.TryGetValue(field, out var entries))
        {
            return ReadOnlyDictionary<string, T>.Empty;
        }

        var map = new Dictionary<string, T>(entries.Count, StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var (key, payload) = MetadataEntry(Bytes(entry));
            if (!map.TryAdd(key, decode(payload)))
            {
                throw new FormatException("Duplicate ORC metadata key.");
            }
        }

        return new(map);
    }

    /// <summary>Reads a pair directly from the owned entry buffer without copying the payload.</summary>
    /// <param name="entry">One key and value message.</param>
    /// <returns>The decoded key and a slice over the value.</returns>
    /// <exception cref="FormatException">Missing or invalid field.</exception>
    private static (string Key, ReadOnlyMemory<byte> Payload) MetadataEntry(byte[] entry)
    {
        var position = 0;
        ReadOnlyMemory<byte>? name = null;
        ReadOnlyMemory<byte>? value = null;
        while (position < entry.Length)
        {
            var (field, wire) = FieldKey(entry, ref position);
            if (field <= SecondField && wire != SecondField)
            {
                throw new FormatException("Invalid ORC metadata wire type.");
            }

            if (wire == 0)
            {
                _ = Varint(entry, ref position);
                continue;
            }

            var size = CheckedLength(wire, entry, ref position);
            if (field == 1)
            {
                name = entry.AsMemory(position, size);
            }
            else if (field == SecondField)
            {
                value = entry.AsMemory(position, size);
            }

            position += size;
        }

        return (MetadataName(name), value ?? throw new FormatException("Missing ORC metadata value."));
    }

    /// <summary>Decodes a required key.</summary>
    /// <param name="name">Encoded name.</param>
    /// <returns>UTF-8 key.</returns>
    /// <exception cref="FormatException">Missing key.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string MetadataName(ReadOnlyMemory<byte>? name) =>
        DecodeString((name ?? throw new FormatException("Missing ORC metadata key.")).Span);

    /// <summary>Reads a nullable unsigned scalar.</summary>
    /// <param name="fields">Message.</param>
    /// <param name="field">Field number.</param>
    /// <returns>Last value or null.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong? OptionalNumber(Fields fields, int field) =>
        fields.TryGetValue(field, out var values) ? ReadNumber(values[^1]) : null;

    /// <summary>Reads a nullable unsigned 32-bit field.</summary>
    /// <param name="fields">Message.</param>
    /// <param name="field">Field number.</param>
    /// <returns>Last value or null.</returns>
    /// <exception cref="FormatException">Overflow.</exception>
    private static uint? OptionalUInt32(Fields fields, int field)
    {
        var value = OptionalNumber(fields, field);
        return value > uint.MaxValue ? throw new FormatException("ORC metadata exceeds UInt32.") : (uint?)value;
    }

    /// <summary>Reads an optional UTF-8 string.</summary>
    /// <param name="fields">Message.</param>
    /// <param name="field">Field number.</param>
    /// <returns>Last value or null.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string? OptionalText(Fields fields, int field) =>
        fields.TryGetValue(field, out var values) ? DecodeString(Bytes(values[^1])) : null;
}
