// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Numerics;
using System.Runtime.InteropServices;
using NpgsqlTypes;

namespace ReactiveDB.UI.Data.Results;

/// <summary>Lists the types that keep their exact value when a row leaves memory.</summary>
internal static class CellFormats
{
    /// <summary>Bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Gets the encodings of ordinary values.</summary>
    internal static CellFormat[] Scalars { get; } =
    [
        CellFormat.For<bool>(static (writer, value) => writer.Byte(value ? (byte)1 : (byte)0), static (ref reader) => reader.Byte() != 0),
        CellFormat.For<sbyte>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<sbyte>()),
        CellFormat.For<byte>(static (writer, value) => writer.Byte(value), static (ref reader) => reader.Byte()),
        CellFormat.For<short>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<short>()),
        CellFormat.For<ushort>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<ushort>()),
        CellFormat.For<int>(static (writer, value) => writer.Signed(value), static (ref reader) => (int)reader.Signed()),
        CellFormat.For<uint>(static (writer, value) => writer.Unsigned(value), static (ref reader) => (uint)reader.Unsigned()),
        CellFormat.For<long>(static (writer, value) => writer.Signed(value), static (ref reader) => reader.Signed()),
        CellFormat.For<ulong>(static (writer, value) => writer.Unsigned(value), static (ref reader) => reader.Unsigned()),
        CellFormat.For<Int128>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<Int128>()),
        CellFormat.For<UInt128>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<UInt128>()),
        CellFormat.For<Half>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<Half>()),
        CellFormat.For<float>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<float>()),
        CellFormat.For<double>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<double>()),
        CellFormat.For<decimal>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<decimal>()),
        CellFormat.For<BigInteger>(static (writer, value) => writer.Bytes(value.ToByteArray()), static (ref reader) => new BigInteger(reader.Bytes())),
        CellFormat.For<char>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<char>()),
        CellFormat.For<string>(WriteText, static (ref reader) => reader.Byte() == 0 ? reader.Text() : new string(MemoryMarshal.Cast<byte, char>(reader.Bytes()))),
        CellFormat.For<byte[]>(static (writer, value) => writer.Bytes(value), static (ref reader) => reader.Bytes().ToArray()),
        CellFormat.For<Guid>(static (writer, value) => writer.Raw(value), static (ref reader) => reader.Raw<Guid>()),
        CellFormat.For<DateOnly>(static (writer, value) => writer.Signed(value.DayNumber), static (ref reader) => DateOnly.FromDayNumber((int)reader.Signed())),
        CellFormat.For<TimeOnly>(static (writer, value) => writer.Raw(value.Ticks), static (ref reader) => new TimeOnly(reader.Raw<long>())),
        CellFormat.For<DateTime>(WriteDate, static (ref reader) => new DateTime(reader.Raw<long>(), (DateTimeKind)reader.Byte())),
        CellFormat.For<DateTimeOffset>(WriteOffset, static (ref reader) => new DateTimeOffset(reader.Raw<long>(), new TimeSpan(reader.Signed()))),
        CellFormat.For<TimeSpan>(static (writer, value) => writer.Signed(value.Ticks), static (ref reader) => new TimeSpan(reader.Signed())),
        CellFormat.For<StoredText>(WriteStored, static (ref reader) => new StoredText(reader.Text(), ReadText(ref reader), reader.Byte() != 0)),
    ];

    /// <summary>Gets the encodings of values defined by the engine, the providers and the file readers.</summary>
    internal static CellFormat[] Special { get; } =
    [

        // The engine offers no other way to create its binary value from bytes.
        CellFormat.For<Blob>(static (writer, value) => writer.Bytes(value.Bytes), static (ref reader) => Variant.Create(reader.Bytes().ToArray()).Value),
        CellFormat.For<ExactDecimal>(WriteDecimal, static (ref reader) => new ExactDecimal(reader.Raw<Int128>(), reader.Byte())),
        CellFormat.For<Interval>(WriteInterval, static (ref reader) => new Interval((int)reader.Signed(), (int)reader.Signed(), reader.Signed())),
        CellFormat.For<TimeWithOffset>(WriteTime, static (ref reader) => new TimeWithOffset(reader.Signed(), (int)reader.Signed())),
        CellFormat.For<BitString>(WriteBits, ReadBits),
        CellFormat.For<NanosecondTimestamp>(WriteNanoseconds, static (ref reader) => new NanosecondTimestamp(reader.Raw<Int128>(), reader.Byte() != 0)),
        CellFormat.For<BitArray>(WriteArray, ReadArray),
        CellFormat.For<NpgsqlInterval>(WriteProviderInterval, static (ref reader) => new NpgsqlInterval((int)reader.Signed(), (int)reader.Signed(), reader.Signed())),
        CellFormat.For<AvroDecimal>(static (writer, value) => WriteScaled(writer, value.UnscaledValue, value.Scale), static (ref reader) => new AvroDecimal(new(reader.Bytes()), (int)reader.Signed())),
        CellFormat.For<OrcDecimal>(static (writer, value) => WriteScaled(writer, value.UnscaledValue, value.Scale), static (ref reader) => new OrcDecimal(new(reader.Bytes()), (int)reader.Signed())),
        CellFormat.For<AvroNanoseconds>(static (writer, value) => writer.Signed(value.Value), static (ref reader) => new AvroNanoseconds(reader.Signed())),
        CellFormat.For<AvroDuration>(WriteDuration, static (ref reader) => new AvroDuration((uint)reader.Unsigned(), (uint)reader.Unsigned(), (uint)reader.Unsigned())),
        CellFormat.For<OrcTimestamp>(WriteOrc, ReadOrc),
    ];

    /// <summary>Writes text, keeping invalid surrogate pairs that UTF-8 cannot represent.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Text.</param>
    private static void WriteText(CellWriter writer, string value)
    {
        if (value.AsSpan().ContainsAnyInRange('\ud800', '\udfff') && !IsWellFormed(value))
        {
            writer.Byte(1);
            writer.Bytes(MemoryMarshal.AsBytes(value.AsSpan()));
            return;
        }

        writer.Byte(0);
        writer.Text(value);
    }

    /// <summary>Reads text written by <see cref="WriteText"/>.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The text.</returns>
    private static string ReadText(ref CellReader reader) => reader.Byte() == 0 ? reader.Text() : new(MemoryMarshal.Cast<byte, char>(reader.Bytes()));

    /// <summary>Checks surrogate pairs.</summary>
    /// <param name="value">Text.</param>
    /// <returns>Whether every surrogate belongs to a pair.</returns>
    private static bool IsWellFormed(string value)
    {
        var expected = false;
        foreach (var character in value)
        {
            if (char.IsLowSurrogate(character) != expected)
            {
                return false;
            }

            expected = char.IsHighSurrogate(character);
        }

        return !expected;
    }

    /// <summary>Writes a date with its kind.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Date.</param>
    private static void WriteDate(CellWriter writer, DateTime value)
    {
        writer.Raw(value.Ticks);
        writer.Byte((byte)value.Kind);
    }

    /// <summary>Writes a date with its offset.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Date.</param>
    private static void WriteOffset(CellWriter writer, DateTimeOffset value)
    {
        writer.Raw(value.Ticks);
        writer.Signed(value.Offset.Ticks);
    }

    /// <summary>Writes display text.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Stored text.</param>
    private static void WriteStored(CellWriter writer, StoredText value)
    {
        writer.Text(value.Type);
        WriteText(writer, value.Text);
        writer.Byte(value.IsNumeric ? (byte)1 : (byte)0);
    }

    /// <summary>Writes a wide decimal.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Decimal.</param>
    private static void WriteDecimal(CellWriter writer, ExactDecimal value)
    {
        writer.Raw(value.Coefficient);
        writer.Byte((byte)value.Scale);
    }

    /// <summary>Writes an interval.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Interval.</param>
    private static void WriteInterval(CellWriter writer, Interval value)
    {
        writer.Signed(value.Months);
        writer.Signed(value.Days);
        writer.Signed(value.Microseconds);
    }

    /// <summary>Writes a PostgreSQL interval.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Interval.</param>
    private static void WriteProviderInterval(CellWriter writer, NpgsqlInterval value)
    {
        writer.Signed(value.Months);
        writer.Signed(value.Days);
        writer.Signed(value.Time);
    }

    /// <summary>Writes a time with its offset.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Time.</param>
    private static void WriteTime(CellWriter writer, TimeWithOffset value)
    {
        writer.Signed(value.LocalMicroseconds);
        writer.Signed(value.OffsetSeconds);
    }

    /// <summary>Writes a timestamp with nanoseconds.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Timestamp.</param>
    private static void WriteNanoseconds(CellWriter writer, NanosecondTimestamp value)
    {
        writer.Raw(value.NanosecondsSinceUnixEpoch);
        writer.Byte(value.IsAdjustedToUtc ? (byte)1 : (byte)0);
    }

    /// <summary>Writes a bit string.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Bits.</param>
    private static void WriteBits(CellWriter writer, BitString value)
    {
        writer.Unsigned((ulong)value.Length);
        writer.Bytes(value.ToByteArray());
    }

    /// <summary>Reads a bit string.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The bits.</returns>
    private static BitString ReadBits(ref CellReader reader)
    {
        var length = reader.Length();
        return BitString.FromBytes(reader.Bytes(), length);
    }

    /// <summary>Writes the bits returned by PostgreSQL and MySQL.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Bits.</param>
    private static void WriteArray(CellWriter writer, BitArray value)
    {
        var bytes = new byte[(value.Length + ByteBits - 1) / ByteBits];
        value.CopyTo(bytes, 0);
        writer.Unsigned((ulong)value.Length);
        writer.Bytes(bytes);
    }

    /// <summary>Reads bits written by <see cref="WriteArray"/>.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The bits.</returns>
    private static BitArray ReadArray(ref CellReader reader)
    {
        var length = reader.Length();
        return new(reader.Bytes().ToArray()) { Length = length };
    }

    /// <summary>Writes an integer with a decimal scale.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Unscaled integer.</param>
    /// <param name="scale">Digits after the point.</param>
    private static void WriteScaled(CellWriter writer, BigInteger value, int scale)
    {
        writer.Bytes(value.ToByteArray());
        writer.Signed(scale);
    }

    /// <summary>Writes an Avro duration.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Duration.</param>
    private static void WriteDuration(CellWriter writer, AvroDuration value)
    {
        writer.Unsigned(value.Months);
        writer.Unsigned(value.Days);
        writer.Unsigned(value.Milliseconds);
    }

    /// <summary>Writes an ORC timestamp.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Timestamp.</param>
    private static void WriteOrc(CellWriter writer, OrcTimestamp value)
    {
        writer.Signed(value.SecondsSince2015);
        writer.Signed(value.Nanoseconds);
        writer.Byte(value.IsInstant ? (byte)1 : (byte)0);
        writer.Byte(value.WriterTimeZone is null ? (byte)0 : (byte)1);
        writer.Text(value.WriterTimeZone ?? string.Empty);
    }

    /// <summary>Reads an ORC timestamp.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The timestamp.</returns>
    private static object ReadOrc(ref CellReader reader)
    {
        var seconds = reader.Signed();
        var nanoseconds = (int)reader.Signed();
        var instant = reader.Byte() != 0;
        var known = reader.Byte() != 0;
        var zone = reader.Text();
        return new OrcTimestamp(seconds, nanoseconds, instant, known ? zone : null);
    }
}
