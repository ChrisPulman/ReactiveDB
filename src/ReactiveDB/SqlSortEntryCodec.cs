// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Bounded, transient serialization for external sort rows; never deserializes CLR object graphs.</summary>
internal static class SqlSortEntryCodec
{
    /// <summary>Transient tag for Null values.</summary>
    private const byte NullTag = 0;

    /// <summary>Transient tag for Boolean values.</summary>
    private const byte BooleanTag = 1;

    /// <summary>Transient tag for Byte values.</summary>
    private const byte ByteTag = 2;

    /// <summary>Transient tag for SignedByte values.</summary>
    private const byte SignedByteTag = 3;

    /// <summary>Transient tag for Int16 values.</summary>
    private const byte Int16Tag = 4;

    /// <summary>Transient tag for UInt16 values.</summary>
    private const byte UInt16Tag = 5;

    /// <summary>Transient tag for Int32 values.</summary>
    private const byte Int32Tag = 6;

    /// <summary>Transient tag for UInt32 values.</summary>
    private const byte UInt32Tag = 7;

    /// <summary>Transient tag for Int64 values.</summary>
    private const byte Int64Tag = 8;

    /// <summary>Transient tag for UInt64 values.</summary>
    private const byte UInt64Tag = 9;

    /// <summary>Transient tag for Single values.</summary>
    private const byte SingleTag = 10;

    /// <summary>Transient tag for Double values.</summary>
    private const byte DoubleTag = 11;

    /// <summary>Transient tag for Decimal values.</summary>
    private const byte DecimalTag = 12;

    /// <summary>Transient tag for String values.</summary>
    private const byte StringTag = 13;

    /// <summary>Transient tag for DateTime values.</summary>
    private const byte DateTimeTag = 14;

    /// <summary>Transient tag for DateTimeOffset values.</summary>
    private const byte DateTimeOffsetTag = 15;

    /// <summary>Transient tag for DateOnly values.</summary>
    private const byte DateOnlyTag = 16;

    /// <summary>Transient tag for TimeOnly values.</summary>
    private const byte TimeOnlyTag = 17;

    /// <summary>Transient tag for TimeSpan values.</summary>
    private const byte TimeSpanTag = 18;

    /// <summary>Transient tag for Guid values.</summary>
    private const byte GuidTag = 19;

    /// <summary>Transient tag for Blob values.</summary>
    private const byte BlobTag = 20;

    /// <summary>Transient tag for Bytes values.</summary>
    private const byte BytesTag = 21;

    /// <summary>Transient tag for Array values.</summary>
    private const byte ArrayTag = 22;

    /// <summary>Transient tag for Record values.</summary>
    private const byte RecordTag = 23;

    /// <summary>Transient tag for Dictionary values.</summary>
    private const byte DictionaryTag = 24;

    /// <summary>Transient tag for Int128 values.</summary>
    private const byte Int128Tag = 25;

    /// <summary>Transient tag for UInt128 values.</summary>
    private const byte UInt128Tag = 26;

    /// <summary>Transient tag for ExactDecimal values.</summary>
    private const byte ExactDecimalTag = 27;

    /// <summary>Transient tag for Interval values.</summary>
    private const byte IntervalTag = 28;

    /// <summary>Transient tag for Bits values.</summary>
    private const byte BitsTag = 29;

    /// <summary>Transient tag for Character values.</summary>
    private const byte CharacterTag = 30;

    /// <summary>Composite table identity tag.</summary>
    private const byte CompositeKeyTag = 31;

    /// <summary>Catalog enumeration tag.</summary>
    private const byte EnumTag = 32;

    /// <summary>Unbounded integer tag.</summary>
    private const byte BigIntegerTag = 33;

    /// <summary>Tag for an immutable list value.</summary>
    private const byte ListTag = 34;

    /// <summary>Transient tag for struct values, whose type decides equality and ordering.</summary>
    private const byte StructTag = 35;

    /// <summary>Transient tag for fixed-size array values.</summary>
    private const byte FixedArrayTag = 36;

    /// <summary>Transient tag for dates and timestamps outside the CLR range or precision.</summary>
    private const byte ExtendedTemporalTag = 37;

    /// <summary>Transient tag for time values with a UTC offset.</summary>
    private const byte TimeWithOffsetTag = 38;

    /// <summary>Transient tag for a join with independently nullable inputs.</summary>
    private const byte JoinTag = 39;

    /// <summary>Width of a GUID.</summary>
    private const int GuidWidth = 16;

    /// <summary>Bits in an integer limb.</summary>
    private const int LimbBits = 64;

    /// <summary>Bits in a packed byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Reservation for tuple and container headers.</summary>
    private const long EntryOverhead = 128;

    /// <summary>Maximum decoded-to-wire charge multiplier.</summary>
    private const long ChargeMultiplier = 24;

    /// <summary>At least one key tag and one value tag occur per dictionary item.</summary>
    private const int DictionaryMinimumItemWidth = 2;

    /// <summary>Maximum nesting accepted by the transient format.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Measures the exact wire length without allocating a row buffer.</summary>
    /// <param name="entry">Sort row.</param>
    /// <returns>Encoded length.</returns>
    internal static int GetEncodedSize(SqlSortEntry entry)
    {
        using var stream = new CountingStream();
        using var writer = new BinaryWriter(stream);
        WriteEntry(writer, entry);
        return checked((int)stream.Length);
    }

    /// <summary>Charges a conservative allowance for wire bytes, decoded objects and collection slots.</summary>
    /// <param name="encodedSize">Length of the encoded row.</param>
    /// <returns>Retained byte allowance.</returns>
    internal static long EstimateCharge(int encodedSize) => EntryOverhead + (encodedSize * ChargeMultiplier);

    /// <summary>Encodes after measuring, allowing callers to reserve before allocating.</summary>
    /// <param name="entry">Sort row.</param>
    /// <returns>Owned bytes.</returns>
    internal static byte[] Encode(SqlSortEntry entry)
    {
        var bytes = new byte[GetEncodedSize(entry)];
        using var stream = new MemoryStream(bytes, true);
        using var writer = new BinaryWriter(stream);
        WriteEntry(writer, entry);
        return bytes;
    }

    /// <summary>Decodes a validated run record with lengths bounded by its containing buffer.</summary>
    /// <param name="bytes">One complete encoded entry.</param>
    /// <returns>Restored sort row.</returns>
    /// <exception cref="InvalidDataException">The encoded entry is corrupt.</exception>
    internal static SqlSortEntry Decode(byte[] bytes)
    {
        try
        {
            using var stream = new MemoryStream(bytes, false);
            using var reader = new BinaryReader(stream);
            var position = reader.ReadInt64();
            var keys = ReadValue(reader, 0) as object?[] ?? throw new InvalidDataException("sort: invalid key tuple.");
            var payload = ReadValue(reader, 0);
            if (stream.Position != stream.Length)
            {
                throw new InvalidDataException("sort: trailing spill data.");
            }

            return new(position, keys, payload);
        }
        catch (Exception error) when (error is EndOfStreamException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException("sort: corrupt spill entry.", error);
        }
    }

    /// <summary>Writes an entry header and typed values.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="entry">Sort tuple.</param>
    private static void WriteEntry(BinaryWriter writer, SqlSortEntry entry)
    {
        writer.Write(entry.Position);
        WriteValue(writer, entry.Keys, 0);
        WriteValue(writer, entry.Payload, 0);
    }

    /// <summary>Writes a length-delimited supported value.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Supported SQL value.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <exception cref="InvalidOperationException">The value exceeds format limits or is invalid.</exception>
    private static void WriteValue(BinaryWriter writer, object? value, int depth)
    {
        if (depth > MaximumDepth)
        {
            throw new InvalidOperationException("sort: resource limit exceeded by nested spill value.");
        }

        if (value is null)
        {
            writer.Write(NullTag);
            return;
        }

        if (WriteSmallInteger(writer, value)
            || WriteNumeric(writer, value)
            || WriteTemporal(writer, value)
            || WriteWideInteger(writer, value)
            || WriteTextAndIdentity(writer, value)
            || WriteBinary(writer, value)
            || WriteCompound(writer, value, depth))
        {
            return;
        }

        throw new InvalidOperationException($"sort: resource limit: spill encoding does not support {value.GetType().Name}.");
    }

    /// <summary>Writes booleans and small integer values.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Non-null SQL value.</param>
    /// <returns>Whether the value belongs to this family.</returns>
    private static bool WriteSmallInteger(BinaryWriter writer, object value)
    {
        switch (value)
        {
            case bool item:
            {
                writer.Write(BooleanTag);
                writer.Write(item);
                return true;
            }

            case byte item:
            {
                writer.Write(ByteTag);
                writer.Write(item);
                return true;
            }

            case sbyte item:
            {
                writer.Write(SignedByteTag);
                writer.Write(item);
                return true;
            }

            case short item:
            {
                writer.Write(Int16Tag);
                writer.Write(item);
                return true;
            }

            case ushort item:
            {
                writer.Write(UInt16Tag);
                writer.Write(item);
                return true;
            }

            case int item:
            {
                writer.Write(Int32Tag);
                writer.Write(item);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Writes supported numeric values.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Non-null SQL value.</param>
    /// <returns>Whether the value belongs to this family.</returns>
    private static bool WriteNumeric(BinaryWriter writer, object value)
    {
        switch (value)
        {
            case uint item:
            {
                writer.Write(UInt32Tag);
                writer.Write(item);
                return true;
            }

            case long item:
            {
                writer.Write(Int64Tag);
                writer.Write(item);
                return true;
            }

            case ulong item:
            {
                writer.Write(UInt64Tag);
                writer.Write(item);
                return true;
            }

            case float item:
            {
                writer.Write(SingleTag);
                writer.Write(item);
                return true;
            }

            case double item:
            {
                writer.Write(DoubleTag);
                writer.Write(item);
                return true;
            }

            case decimal item:
            {
                writer.Write(DecimalTag);
                writer.Write(item);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Writes supported temporal values.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Non-null SQL value.</param>
    /// <returns>Whether the value belongs to this family.</returns>
    private static bool WriteTemporal(BinaryWriter writer, object value)
    {
        switch (value)
        {
            case DateTime item:
            {
                writer.Write(DateTimeTag);
                writer.Write(item.ToBinary());
                return true;
            }

            case DateTimeOffset item:
            {
                writer.Write(DateTimeOffsetTag);
                writer.Write(item.Ticks);
                writer.Write(item.Offset.Ticks);
                return true;
            }

            case DateOnly item:
            {
                writer.Write(DateOnlyTag);
                writer.Write(item.DayNumber);
                return true;
            }

            case TimeOnly item:
            {
                writer.Write(TimeOnlyTag);
                writer.Write(item.Ticks);
                return true;
            }

            case TimeSpan item:
            {
                writer.Write(TimeSpanTag);
                writer.Write(item.Ticks);
                return true;
            }

            case Interval item:
            {
                writer.Write(IntervalTag);
                writer.Write(item.Months);
                writer.Write(item.Days);
                writer.Write(item.Microseconds);
                return true;
            }

            default:
            {
                return WriteOffsetTemporal(writer, value);
            }
        }
    }

    /// <summary>Writes temporal values that the CLR types cannot hold.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Value to encode.</param>
    /// <returns>Whether the value was written.</returns>
    private static bool WriteOffsetTemporal(BinaryWriter writer, object value)
    {
        switch (value)
        {
            case SqlExtendedTemporal item:
            {
                writer.Write(ExtendedTemporalTag);
                writer.Write(item.Count);
                writer.Write((int)item.Unit);
                return true;
            }

            case TimeWithOffset item:
            {
                writer.Write(TimeWithOffsetTag);
                writer.Write(item.LocalMicroseconds);
                writer.Write(item.OffsetSeconds);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Writes wide integers and exact decimal values.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Non-null SQL value.</param>
    /// <returns>Whether the value belongs to this family.</returns>
    private static bool WriteWideInteger(BinaryWriter writer, object value)
    {
        switch (value)
        {
            case Int128 item:
            {
                writer.Write(Int128Tag);
                WriteInteger(writer, (UInt128)item);
                return true;
            }

            case UInt128 item:
            {
                writer.Write(UInt128Tag);
                WriteInteger(writer, item);
                return true;
            }

            case ExactDecimal item:
            {
                writer.Write(ExactDecimalTag);
                WriteInteger(writer, (UInt128)item.Coefficient);
                writer.Write(item.Scale);
                return true;
            }

            case BigInteger item:
            {
                writer.Write(BigIntegerTag);
                writer.Write(item.GetByteCount());
                writer.Write(item.ToByteArray());
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Writes text and GUID identities.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Non-null SQL value.</param>
    /// <returns>Whether the value belongs to this family.</returns>
    private static bool WriteTextAndIdentity(BinaryWriter writer, object value)
    {
        switch (value)
        {
            case char item:
            {
                writer.Write(CharacterTag);
                writer.Write((ushort)item);
                return true;
            }

            case string item:
            {
                writer.Write(StringTag);
                WriteString(writer, item);
                return true;
            }

            case SqlEnumValue { Label: { } label } item when item.Domain.Identity != Guid.Empty:
            {
                writer.Write(EnumTag);
                WriteString(writer, $"{item.Domain.Schema}.{item.Domain.Name}");
                WriteString(writer, label);
                return true;
            }

            case Guid item:
            {
                writer.Write(GuidTag);
                Span<byte> guid = stackalloc byte[GuidWidth];
                _ = item.TryWriteBytes(guid);
                writer.Write(guid);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Writes UTF-16 code units losslessly, including isolated surrogates.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Text.</param>
    private static void WriteString(BinaryWriter writer, string value)
    {
        writer.Write(value.Length);
        foreach (var codeUnit in value)
        {
            writer.Write((ushort)codeUnit);
        }
    }

    /// <summary>Writes supported binary values.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Non-null SQL value.</param>
    /// <returns>Whether the value belongs to this family.</returns>
    private static bool WriteBinary(BinaryWriter writer, object value)
    {
        switch (value)
        {
            case Blob item:
            {
                writer.Write(BlobTag);
                writer.Write(item.Bytes.Length);
                writer.Write(item.Bytes);
                return true;
            }

            case byte[] item:
            {
                writer.Write(BytesTag);
                writer.Write(item.Length);
                writer.Write(item);
                return true;
            }

            case BitString item:
            {
                writer.Write(BitsTag);
                writer.Write(item.Length);
                writer.Write(item.ByteCount);
                writer.Write(item.Bytes);
                return true;
            }

            default:
            {
                return false;
            }
        }
    }

    /// <summary>Stores the bound names of earlier stages so later stages can resolve aliases.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Candidate join payload.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Whether the payload is a pair or an earlier stage.</returns>
    private static bool WriteJoin(BinaryWriter writer, object value, int depth)
    {
        if (value is SqlJoinPair joined)
        {
            writer.Write(JoinTag);
            WriteValue(writer, joined.Left, depth + 1);
            WriteValue(writer, joined.Right, depth + 1);
            return true;
        }

        if (value is not SqlJoinLink link)
        {
            return false;
        }

        writer.Write(DictionaryTag);
        writer.Write(link.Bindings.Count);
        foreach (var (name, read) in link.Bindings)
        {
            WriteValue(writer, name, depth + 1);
            WriteValue(writer, read(link.Pair), depth + 1);
        }

        return true;
    }

    /// <summary>Writes supported compound values.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Non-null SQL value.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Whether the value belongs to this family.</returns>
    private static bool WriteCompound(BinaryWriter writer, object value, int depth)
    {
        switch (value)
        {
            case SqlCompositeKey item:
            {
                writer.Write(CompositeKeyTag);
                WriteValue(writer, item.Parts, depth + 1);
                return true;
            }

            case object?[] item:
            {
                writer.Write(ArrayTag);
                writer.Write(item.Length);
                foreach (var child in item)
                {
                    WriteValue(writer, child, depth + 1);
                }

                return true;
            }

            case ReadOnlyCollection<object?> item:
            {
                writer.Write(item is SqlFixedArray ? FixedArrayTag : ListTag);
                object?[] items = [.. item];
                WriteValue(writer, items, depth);
                return true;
            }

            case SqlRecord item:
            {
                writer.Write(RecordTag);
                WriteValue(writer, item.Key, depth + 1);
                WriteValue(writer, item.Values, depth + 1);
                return true;
            }

            case IReadOnlyDictionary<string, object?> item:
            {
                writer.Write(item is SqlStructValue ? StructTag : DictionaryTag);
                writer.Write(item.Count);
                foreach (var pair in item)
                {
                    WriteValue(writer, pair.Key, depth + 1);
                    WriteValue(writer, pair.Value, depth + 1);
                }

                return true;
            }

            default:
            {
                return WriteJoin(writer, value, depth);
            }
        }
    }

    /// <summary>Writes a fixed-width integer.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="value">Integer bits.</param>
    private static void WriteInteger(BinaryWriter writer, UInt128 value)
    {
        writer.Write((ulong)value);
        writer.Write((ulong)(value >> LimbBits));
    }

    /// <summary>Reads a fixed-width integer.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>Decoded value.</returns>
    private static UInt128 ReadInteger(BinaryReader reader) => reader.ReadUInt64() | ((UInt128)reader.ReadUInt64() << LimbBits);

    /// <summary>Reads a value with bounded nesting.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Decoded value.</returns>
    /// <exception cref="InvalidDataException">The value exceeds format limits or is invalid.</exception>
    private static object? ReadValue(BinaryReader reader, int depth)
    {
        if (depth > MaximumDepth)
        {
            throw new InvalidDataException("sort: excessive spill nesting.");
        }

        return reader.ReadByte() switch
        {
            NullTag => null,
            BooleanTag => reader.ReadBoolean(),
            ByteTag => reader.ReadByte(),
            SignedByteTag => reader.ReadSByte(),
            Int16Tag => reader.ReadInt16(),
            UInt16Tag => reader.ReadUInt16(),
            Int32Tag => reader.ReadInt32(),
            UInt32Tag => reader.ReadUInt32(),
            Int64Tag => reader.ReadInt64(),
            UInt64Tag => reader.ReadUInt64(),
            SingleTag => reader.ReadSingle(),
            DoubleTag => reader.ReadDouble(),
            DecimalTag => reader.ReadDecimal(),
            StringTag => ReadString(reader),
            DateTimeTag => DateTime.FromBinary(reader.ReadInt64()),
            DateTimeOffsetTag => new DateTimeOffset(reader.ReadInt64(), new TimeSpan(reader.ReadInt64())),
            DateOnlyTag => DateOnly.FromDayNumber(reader.ReadInt32()),
            TimeOnlyTag => new TimeOnly(reader.ReadInt64()),
            TimeSpanTag => new TimeSpan(reader.ReadInt64()),
            GuidTag => new Guid(ReadBytes(reader, GuidWidth)),
            BlobTag => new Blob(ReadBytes(reader, ReadCount(reader))),
            BytesTag => ReadBytes(reader, ReadCount(reader)),
            ArrayTag => ReadArray(reader, depth),
            ListTag => Array.AsReadOnly(ReadItems(reader, depth)),
            FixedArrayTag => new SqlFixedArray(ReadItems(reader, depth)),
            RecordTag => ReadRecord(reader, depth),
            JoinTag => new SqlJoinPair(ReadJoinSide(reader, depth), ReadJoinSide(reader, depth)),
            DictionaryTag => ReadDictionary(reader, depth),
            StructTag => new SqlStructValue(ReadDictionary(reader, depth)),
            Int128Tag => (Int128)ReadInteger(reader),
            UInt128Tag => ReadInteger(reader),
            ExactDecimalTag => new ExactDecimal((Int128)ReadInteger(reader), reader.ReadInt32()),
            IntervalTag => new Interval(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt64()),
            ExtendedTemporalTag => new SqlExtendedTemporal(reader.ReadInt64(), (SqlTemporalUnit)reader.ReadInt32()),
            TimeWithOffsetTag => new TimeWithOffset(reader.ReadInt64(), reader.ReadInt32()),
            BitsTag => ReadBits(reader),
            CharacterTag => (char)reader.ReadUInt16(),
            CompositeKeyTag => ReadCompositeKey(reader, depth),
            EnumTag => ReadEnum(reader),
            BigIntegerTag => new BigInteger(ReadBytes(reader, ReadCount(reader))),
            _ => throw new InvalidDataException("sort: unknown spill value tag."),
        };
    }

    /// <summary>Recreates a composite row identity from its stored components.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Restored key.</returns>
    /// <exception cref="InvalidDataException">The key components are invalid.</exception>
    private static SqlCompositeKey ReadCompositeKey(BinaryReader reader, int depth) =>
        ReadValue(reader, depth + 1) is object?[] parts ? new(parts) : throw new InvalidDataException("sort: invalid composite identity.");

    /// <summary>Resolves an enumeration label in the catalog of the running statement.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>Catalog value.</returns>
    /// <exception cref="InvalidDataException">The type or the label is unknown.</exception>
    private static object ReadEnum(BinaryReader reader) =>
        SqlNamedType.Find(ReadString(reader))?.Convert(ReadString(reader)) ?? throw new InvalidDataException("sort: unknown enum value.");

    /// <summary>Validates a count before any allocation.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="minimumWidth">Minimum wire width per item.</param>
    /// <returns>Decoded value.</returns>
    /// <exception cref="InvalidDataException">The value exceeds format limits or is invalid.</exception>
    private static int ReadCount(BinaryReader reader, int minimumWidth = 1)
    {
        var count = reader.ReadInt32();
        if (count < 0 || count > (reader.BaseStream.Length - reader.BaseStream.Position) / minimumWidth)
        {
            throw new InvalidDataException("sort: invalid spill length.");
        }

        return count;
    }

    /// <summary>Reads exactly the requested bytes.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="count">Byte count.</param>
    /// <returns>Decoded value.</returns>
    /// <exception cref="InvalidDataException">The value exceeds format limits or is invalid.</exception>
    private static byte[] ReadBytes(BinaryReader reader, int count)
    {
        if (count > reader.BaseStream.Length - reader.BaseStream.Position)
        {
            throw new InvalidDataException("sort: truncated spill value.");
        }

        return reader.ReadBytes(count);
    }

    /// <summary>Reads UTF-16 code units losslessly, including isolated surrogates.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>Decoded value.</returns>
    private static string ReadString(BinaryReader reader)
    {
        var count = ReadCount(reader, sizeof(char));
        return string.Create(count, reader, static (characters, input) =>
        {
            for (var index = 0; index < characters.Length; index++)
            {
                characters[index] = (char)input.ReadUInt16();
            }
        });
    }

    /// <summary>Reads a tuple.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Decoded value.</returns>
    private static object?[] ReadArray(BinaryReader reader, int depth)
    {
        var values = new object?[ReadCount(reader)];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = ReadValue(reader, depth + 1);
        }

        return values;
    }

    /// <summary>Reads the items of an immutable list value.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Restored items.</returns>
    /// <exception cref="InvalidDataException">The list items are invalid.</exception>
    private static object?[] ReadItems(BinaryReader reader, int depth) =>
        ReadValue(reader, depth) as object?[] ?? throw new InvalidDataException("sort: invalid list value.");

    /// <summary>Reads a table row and preserves its identity.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Decoded value.</returns>
    /// <exception cref="InvalidDataException">The value exceeds format limits or is invalid.</exception>
    private static SqlRecord ReadRecord(BinaryReader reader, int depth)
    {
        var key = ReadValue(reader, depth + 1) ?? throw new InvalidDataException("sort: missing row identity.");
        var values = ReadValue(reader, depth + 1) as object?[] ?? throw new InvalidDataException("sort: invalid row values.");
        return new(key, values);
    }

    /// <summary>Reads a row or the absent side of an outer join.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="depth">Pair nesting depth.</param>
    /// <returns>Decoded input row.</returns>
    /// <exception cref="InvalidDataException">The encoded input is not a row.</exception>
    private static IReadOnlyDictionary<string, object?>? ReadJoinSide(BinaryReader reader, int depth) =>
        ReadValue(reader, depth + 1) switch
        {
            null => null,
            IReadOnlyDictionary<string, object?> row => row,
            _ => throw new InvalidDataException("sort: invalid join input."),
        };

    /// <summary>Reads a derived row.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Decoded value.</returns>
    /// <exception cref="InvalidDataException">The value exceeds format limits or is invalid.</exception>
    private static Dictionary<string, object?> ReadDictionary(BinaryReader reader, int depth)
    {
        var count = ReadCount(reader, DictionaryMinimumItemWidth);
        var values = new Dictionary<string, object?>(count, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < count; index++)
        {
            var key = ReadValue(reader, depth + 1) as string ?? throw new InvalidDataException("sort: invalid row field.");
            if (!values.TryAdd(key, ReadValue(reader, depth + 1)))
            {
                throw new InvalidDataException("sort: duplicate row field.");
            }
        }

        return values;
    }

    /// <summary>Reads packed bits with validated physical and logical widths.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>Decoded value.</returns>
    /// <exception cref="InvalidDataException">The value exceeds format limits or is invalid.</exception>
    private static BitString ReadBits(BinaryReader reader)
    {
        var length = reader.ReadInt32();
        var bytes = ReadCount(reader);
        if (length < 0 || ((long)length + BitsPerByte - 1) / BitsPerByte != bytes)
        {
            throw new InvalidDataException("sort: invalid bit length.");
        }

        return new(ReadBytes(reader, bytes), length);
    }

    /// <summary>Measures consecutive entries with one writer.</summary>
    internal sealed class Meter : IDisposable
    {
        /// <summary>Discards encoded bytes.</summary>
        private readonly CountingStream _stream = new();

        /// <summary>Encodes into the counting stream.</summary>
        private readonly BinaryWriter _writer;

        /// <summary>Initializes a new instance of the <see cref="Meter"/> class.</summary>
        internal Meter() => _writer = new(_stream);

        /// <inheritdoc/>
        public void Dispose()
        {
            _writer.Dispose();
            _stream.Dispose();
        }

        /// <summary>Measures the exact wire length of one entry.</summary>
        /// <param name="entry">Sort row.</param>
        /// <returns>Encoded length.</returns>
        internal int Measure(SqlSortEntry entry)
        {
            _stream.Reset();
            WriteEntry(_writer, entry);
            return checked((int)_stream.Length);
        }
    }

    /// <summary>Counts writes without retaining any encoded data.</summary>
    private sealed class CountingStream : MemoryStream
    {
        /// <summary>Number of written bytes.</summary>
        private long _length;

        /// <inheritdoc/>
        public override long Length => _length;

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => _length = checked(_length + count);

        /// <inheritdoc/>
        public override void Write(ReadOnlySpan<byte> buffer) => _length = checked(_length + buffer.Length);

        /// <inheritdoc/>
        public override void WriteByte(byte value) => _length = checked(_length + 1);

        /// <summary>Starts another measurement.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal void Reset() => _length = 0;
    }
}
