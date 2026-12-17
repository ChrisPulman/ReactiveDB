// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Managed Parquet PLAIN physical value codec, excluding levels and page framing.</summary>
internal static class ParquetPlain
{
    /// <summary>Legacy timestamp payload width.</summary>
    private const int Int96Bytes = 12;

    /// <summary>Julian day of the first supported Gregorian date.</summary>
    private const uint FirstJulianDay = 1_721_426;

    /// <summary>Julian day of the last supported Gregorian date.</summary>
    private const uint LastJulianDay = 5_373_484;

    /// <summary>Nanoseconds in a day.</summary>
    private const ulong NanosecondsPerDay = 86_400_000_000_000;

    /// <summary>Nanoseconds in one DateTime tick.</summary>
    private const ulong NanosecondsPerTick = 100;

    /// <summary>Boolean physical name.</summary>
    private const string BooleanType = "BOOLEAN";

    /// <summary>Variable byte array physical name.</summary>
    private const string BytesType = "BYTE_ARRAY";

    /// <summary>Bits per byte and wide numeric bytes.</summary>
    private const int Octet = 8;

    /// <summary>Integer and length prefix bytes.</summary>
    private const int Word = 4;

    /// <summary>Encodes non-null values using a physical type name.</summary>
    /// <param name="type">BOOLEAN, INT32, INT64, FLOAT, DOUBLE, BYTE_ARRAY or FIXED_LEN_BYTE_ARRAY.</param>
    /// <param name="values">Values of the exact corresponding CLR types.</param>
    /// <param name="fixedLength">Positive byte width for fixed arrays.</param>
    /// <returns>Encoded page value bytes.</returns>
    /// <exception cref="ArgumentException">Invalid fixed width or value length.</exception>
    internal static byte[] Encode(string type, object[] values, int fixedLength = 0)
    {
        ArgumentNullException.ThrowIfNull(values);
        var width = Width(type, fixedLength);
        if (type == BooleanType)
        {
            return EncodeBooleans(values);
        }

        using var stream = new MemoryStream();
        Span<byte> scratch = stackalloc byte[Octet];
        for (var i = 0; i < values.Length; i++)
        {
            var value = values[i];
            ArgumentNullException.ThrowIfNull(value);
            switch (type)
            {
                case "INT32":
                {
                    BinaryPrimitives.WriteInt32LittleEndian(scratch, (int)value);
                    stream.Write(scratch[..width]);
                    break;
                }

                case "INT64":
                {
                    BinaryPrimitives.WriteInt64LittleEndian(scratch, (long)value);
                    stream.Write(scratch[..width]);
                    break;
                }

                case "FLOAT":
                {
                    BinaryPrimitives.WriteSingleLittleEndian(scratch, (float)value);
                    stream.Write(scratch[..width]);
                    break;
                }

                case "DOUBLE":
                {
                    BinaryPrimitives.WriteDoubleLittleEndian(scratch, (double)value);
                    stream.Write(scratch[..width]);
                    break;
                }

                default:
                {
                    var bytes = (byte[])value;
                    if (type == BytesType)
                    {
                        BinaryPrimitives.WriteInt32LittleEndian(scratch, bytes.Length);
                        stream.Write(scratch[..Word]);
                    }
                    else if (bytes.Length != width)
                    {
                        throw new ArgumentException("Incorrect fixed byte array length.", nameof(values));
                    }

                    stream.Write(bytes);
                    break;
                }
            }
        }

        return stream.ToArray();
    }

    /// <summary>Decodes exactly the specified count, rejecting truncated or trailing bytes.</summary>
    /// <param name="type">Physical type name.</param>
    /// <param name="data">Encoded value bytes.</param>
    /// <param name="count">Number of non-null values.</param>
    /// <param name="fixedLength">Positive byte width for fixed arrays.</param>
    /// <returns>Decoded values.</returns>
    /// <exception cref="FormatException">Malformed payload.</exception>
    internal static object[] Decode(string type, byte[] data, int count, int fixedLength = 0)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var width = type == "INT96" ? Int96Bytes : Width(type, fixedLength);
        var minimum = type == BooleanType ? ((long)count + Octet - 1) / Octet : (long)count * width;
        if (minimum > data.Length)
        {
            throw new FormatException("Truncated PLAIN values.");
        }

        var result = new object[count];
        var offset = 0;
        for (var i = 0; i < count; i++)
        {
            if (type == BooleanType)
            {
                result[i] = (data[i / Octet] & (1 << (i % Octet))) != 0;
                continue;
            }

            var length = width;
            if (type == BytesType)
            {
                Require(data, offset, Word);
                length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
                offset += Word;
            }

            Require(data, offset, length);
            var span = data.AsSpan(offset, length);
            result[i] = type switch
            {
                "INT32" => BinaryPrimitives.ReadInt32LittleEndian(span),
                "INT64" => BinaryPrimitives.ReadInt64LittleEndian(span),
                "INT96" => DecodeInt96(span),
                "FLOAT" => BinaryPrimitives.ReadSingleLittleEndian(span),
                "DOUBLE" => BinaryPrimitives.ReadDoubleLittleEndian(span),
                _ => (object)span.ToArray(),
            };
            offset += length;
        }

        if ((type == BooleanType ? minimum : offset) != data.Length)
        {
            throw new FormatException("Trailing PLAIN bytes.");
        }

        return result;
    }

    /// <summary>Reads a legacy timestamp, truncating sub-tick nanoseconds within its day.</summary>
    /// <param name="value">Exactly twelve little-endian bytes.</param>
    /// <returns>A timestamp with unspecified time zone.</returns>
    /// <exception cref="FormatException">The Julian day or time of day is outside the supported range.</exception>
    private static DateTime DecodeInt96(ReadOnlySpan<byte> value)
    {
        var nanoseconds = BinaryPrimitives.ReadUInt64LittleEndian(value);
        var day = BinaryPrimitives.ReadUInt32LittleEndian(value[Octet..]);
        if (day is < FirstJulianDay or > LastJulianDay || nanoseconds >= NanosecondsPerDay)
        {
            throw new FormatException("Invalid INT96 timestamp.");
        }

        var ticks = (((long)day - FirstJulianDay) * TimeSpan.TicksPerDay) + (long)(nanoseconds / NanosecondsPerTick);
        return new(ticks, DateTimeKind.Unspecified);
    }

    /// <summary>Packs boolean values without stream seeks.</summary>
    /// <param name="values">Non-null boolean values.</param>
    /// <returns>Packed least significant bits first.</returns>
    private static byte[] EncodeBooleans(object[] values)
    {
        var bytes = new byte[(values.Length / Octet) + (values.Length % Octet == 0 ? 0 : 1)];
        for (var i = 0; i < values.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(values[i]);
            if ((bool)values[i])
            {
                bytes[i / Octet] |= (byte)(1 << (i % Octet));
            }
        }

        return bytes;
    }

    /// <summary>Validates physical type and returns its fixed width or length prefix width.</summary>
    /// <param name="type">Physical type.</param>
    /// <param name="fixedLength">Schema width.</param>
    /// <returns>Value or prefix width.</returns>
    /// <exception cref="ArgumentException">Unsupported type or width.</exception>
    private static int Width(string type, int fixedLength)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type == BooleanType)
        {
            return 0;
        }

        if (type == "INT32" || type == "FLOAT" || type == BytesType)
        {
            return Word;
        }

        if (type == "INT64" || type == "DOUBLE")
        {
            return Octet;
        }

        if (type == "FIXED_LEN_BYTE_ARRAY" && fixedLength > 0)
        {
            return fixedLength;
        }

        throw new ArgumentException("Unsupported physical type or invalid fixed length.", nameof(type));
    }

    /// <summary>Checks a payload slice without overflow.</summary>
    /// <param name="data">Payload.</param>
    /// <param name="offset">Slice offset.</param>
    /// <param name="length">Slice length.</param>
    /// <exception cref="FormatException">Invalid bounds.</exception>
    private static void Require(byte[] data, int offset, int length)
    {
        if (length < 0 || length > data.Length - offset)
        {
            throw new FormatException("Invalid PLAIN value length.");
        }
    }
}
