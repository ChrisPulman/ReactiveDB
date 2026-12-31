// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Text;

namespace ReactiveDB;

/// <summary>Decodes physical SQLite records.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Lengths of NULL, the six integer widths and the floating point serial type.</summary>
    /// <remarks>
    /// The two integer constants are handled by <see cref="SerialLength"/>. The compiler names a constant table after its hash, and
    /// Microsoft Defender used the hash of the ten-entry table to recognize malware that reads SQLite files. See docs/Releases.md.
    /// </remarks>
    private static readonly byte[] SerialSizes = [0, 1, 2, 3, 4, 6, 8, 8];

    /// <summary>Checks a field against its enclosing region.</summary>
    /// <param name="offset">Offset input.</param>
    /// <param name="length">Length input.</param>
    /// <param name="limit">Limit input.</param>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private static void Require(int offset, int length, int limit)
    {
        if (offset < 0 || length < 0 || offset > limit - length)
        {
            throw new InvalidDataException("SQLite field exceeds its enclosing region.");
        }
    }

    /// <summary>Reads an unsigned SQLite varint without crossing its enclosing boundary.</summary>
    /// <param name="bytes">Bytes input.</param>
    /// <param name="offset">Offset input.</param>
    /// <param name="limit">Limit input.</param>
    /// <returns>Unsigned varint value.</returns>
    private static ulong ReadVarint(ReadOnlySpan<byte> bytes, ref int offset, int limit)
    {
        ulong value = 0;
        for (var i = 0; i < ShortVarintBytes; i++)
        {
            Require(offset, 1, limit);
            var b = bytes[offset];
            offset++;
            value = (value << VarintBits) | (uint)(b & VarintMask);
            if (b < ContinuationBit)
            {
                return value;
            }
        }

        Require(offset, 1, limit);
        var last = bytes[offset];
        offset++;
        return (value << ByteBits) | last;
    }

    /// <summary>Gets the byte length of a serial value.</summary>
    /// <param name="serial">Serial input.</param>
    /// <returns>Encoded byte length.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private static ulong SerialLength(ulong serial)
    {
        if (serial < (ulong)SerialSizes.Length)
        {
            return SerialSizes[serial];
        }

        if (serial < FirstVariableSerial)
        {
            // The integer constants 0 and 1 are stored in the serial type and have no bytes.
            return serial <= ZeroSerial + 1 ? 0UL : throw new InvalidDataException("Reserved SQLite serial type.");
        }

        return (serial - FirstVariableSerial) / sizeof(short);
    }

    /// <summary>Decodes fixed-width numeric storage.</summary>
    /// <param name="serial">Serial input.</param>
    /// <param name="field">Field input.</param>
    /// <returns>Decoded scalar value.</returns>
    private static object? DecodeScalar(ulong serial, ReadOnlySpan<byte> field)
    {
        if (serial == 0)
        {
            return null;
        }

        if (serial >= ZeroSerial)
        {
            return (long)(serial - ZeroSerial);
        }

        if (serial == FloatSerial)
        {
            return BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64BigEndian(field));
        }

        long integer = (field[0] & ContinuationBit) != 0 ? -1 : 0;
        foreach (var b in field)
        {
            integer = (integer << ByteBits) | b;
        }

        return integer;
    }

    /// <summary>Decodes a complete record with strict header and body bounds.</summary>
    /// <param name="payload">Payload input.</param>
    /// <returns>Physical record values.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private ReadOnlyCollection<object?> DecodeRecord(ReadOnlySpan<byte> payload)
    {
        var offset = 0;
        var headerLength = ReadVarint(payload, ref offset, payload.Length);
        if (headerLength < (ulong)offset || headerLength > (ulong)payload.Length)
        {
            throw new InvalidDataException("Invalid SQLite record header length.");
        }

        var end = (int)headerLength;
        var body = end;
        var values = new List<object?>();
        while (offset < end)
        {
            if (values.Count >= MaximumColumns)
            {
                throw new InvalidDataException("SQLite record exceeds the column limit.");
            }

            var serial = ReadVarint(payload, ref offset, end);
            var size = SerialLength(serial);
            if (size > (ulong)(payload.Length - body))
            {
                throw new InvalidDataException("Truncated SQLite record value.");
            }

            values.Add(DecodeValue(serial, payload.Slice(body, (int)size)));
            body += (int)size;
        }

        if (body != payload.Length)
        {
            throw new InvalidDataException("SQLite record has trailing payload bytes.");
        }

        return values.AsReadOnly();
    }

    /// <summary>Decodes a checked value slice.</summary>
    /// <param name="serial">Serial input.</param>
    /// <param name="field">Field input.</param>
    /// <returns>Decoded storage value.</returns>
    /// <exception cref="InvalidDataException">Snapshot fields or record boundaries are invalid.</exception>
    private object? DecodeValue(ulong serial, ReadOnlySpan<byte> field)
    {
        if (serial < FirstVariableSerial)
        {
            return DecodeScalar(serial, field);
        }

        if ((serial & 1) == 0)
        {
            return field.ToArray();
        }

        try
        {
            return _encoding.GetString(field);
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException("Invalid SQLite text bytes.", ex);
        }
    }
}
