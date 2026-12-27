// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Decodes binary variants and rebuilds variants whose parts are stored in typed columns.</summary>
internal static class IcebergVariant
{
    /// <summary>Field with the binary value.</summary>
    private const string ValueField = "value";

    /// <summary>Field with the typed value.</summary>
    private const string TypedField = "typed_value";

    /// <summary>Largest accepted nesting depth.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Mask of the basic type in a value header.</summary>
    private const int BasicMask = 3;

    /// <summary>Bits before the type details in a value header.</summary>
    private const int BasicBits = 2;

    /// <summary>Basic type of a short string.</summary>
    private const int ShortText = 1;

    /// <summary>Basic type of an object.</summary>
    private const int ObjectType = 2;

    /// <summary>Header bits of the identifier width in an object.</summary>
    private const int IdentifierShift = 2;

    /// <summary>Header flag of a wide element count in an object.</summary>
    private const int LargeObject = 16;

    /// <summary>Header flag of a wide element count in an array.</summary>
    private const int LargeArray = 4;

    /// <summary>Metadata version mask.</summary>
    private const int VersionMask = 15;

    /// <summary>Header bits before the metadata offset width.</summary>
    private const int MetadataWidthShift = 6;

    /// <summary>Bytes of a wide integer.</summary>
    private const int WideSize = 4;

    /// <summary>Bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Bytes of a 128-bit value.</summary>
    private const int WideNumberSize = 16;

    /// <summary>Nanoseconds of one microsecond.</summary>
    private const int NanosecondsPerMicrosecond = 1000;

    /// <summary>Strict text decoder.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Primitive type identifiers of the binary encoding.</summary>
    private enum Primitive
    {
        /// <summary>A null value.</summary>
        Null = 0,

        /// <summary>The value true.</summary>
        True = 1,

        /// <summary>The value false.</summary>
        False = 2,

        /// <summary>8-bit integer.</summary>
        Int8 = 3,

        /// <summary>16-bit integer.</summary>
        Int16 = 4,

        /// <summary>32-bit integer.</summary>
        Int32 = 5,

        /// <summary>64-bit integer.</summary>
        Int64 = 6,

        /// <summary>Double precision number.</summary>
        Double = 7,

        /// <summary>Exact number with a 32-bit coefficient.</summary>
        Decimal4 = 8,

        /// <summary>Exact number with a 64-bit coefficient.</summary>
        Decimal8 = 9,

        /// <summary>Exact number with a 128-bit coefficient.</summary>
        Decimal16 = 10,

        /// <summary>Calendar date.</summary>
        Date = 11,

        /// <summary>UTC timestamp in microseconds.</summary>
        InstantMicros = 12,

        /// <summary>Timestamp without a time zone in microseconds.</summary>
        TimestampMicros = 13,

        /// <summary>Single precision number.</summary>
        Float = 14,

        /// <summary>Variable length bytes.</summary>
        Binary = 15,

        /// <summary>Unicode text.</summary>
        Text = 16,

        /// <summary>Time of day in microseconds.</summary>
        Time = 17,

        /// <summary>UTC timestamp in nanoseconds.</summary>
        InstantNanos = 18,

        /// <summary>Timestamp without a time zone in nanoseconds.</summary>
        TimestampNanos = 19,

        /// <summary>Universally unique identifier.</summary>
        Uuid = 20,
    }

    /// <summary>Rebuilds one stored variant.</summary>
    /// <param name="stored">Record with metadata, value and optional typed value.</param>
    /// <returns>The variant, or null when the stored value is not a variant record.</returns>
    /// <exception cref="FormatException">The variant is malformed.</exception>
    internal static object? Read(object stored) =>
        stored is IReadOnlyDictionary<string, object?> record && record.GetValueOrDefault("metadata") is byte[] metadata
            ? Variant.Create(Merge(ReadNames(metadata), record, 0, out _))
            : null;

    /// <summary>Combines the binary and typed parts of one value.</summary>
    /// <param name="names">Field names of the variant.</param>
    /// <param name="stored">Binary and typed parts.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <param name="isMissing">Whether neither part has a value.</param>
    /// <returns>The value. A missing required value is a variant null.</returns>
    /// <exception cref="FormatException">Both parts store the same value.</exception>
    private static object? Merge(string[] names, IReadOnlyDictionary<string, object?> stored, int depth, out bool isMissing)
    {
        var binary = stored.GetValueOrDefault(ValueField);
        var typed = stored.GetValueOrDefault(TypedField);
        isMissing = binary is null && typed is null;
        var plain = binary is null ? null : ReadValue(names, binary as byte[] ?? throw new FormatException("An Iceberg variant value must be binary."), depth);
        switch (typed)
        {
            case null:
                return plain;
            case IReadOnlyDictionary<string, object?> fields:
                return MergeObject(names, binary is null ? [] : plain as Dictionary<string, object?>, fields, depth);
            case var _ when binary is not null:
                throw new FormatException("An Iceberg variant stores a value both as binary and as a typed column.");
            case IReadOnlyList<object?> items:
            {
                var result = new object?[items.Count];
                for (var index = 0; index < result.Length; index++)
                {
                    result[index] = Merge(names, Part(items[index]), depth + 1, out _);
                }

                return result;
            }

            case DateTime { Kind: DateTimeKind.Utc } instant:
                return new DateTimeOffset(instant);
            default:
                return typed;
        }
    }

    /// <summary>Adds typed fields to the remaining binary fields of an object.</summary>
    /// <param name="names">Field names of the variant.</param>
    /// <param name="result">Binary fields, or null when the binary part is not an object.</param>
    /// <param name="fields">Typed fields.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>The complete object.</returns>
    /// <exception cref="FormatException">The binary part is not an object or repeats a typed field.</exception>
    private static Dictionary<string, object?> MergeObject(string[] names, Dictionary<string, object?>? result, IReadOnlyDictionary<string, object?> fields, int depth)
    {
        if (result is null)
        {
            throw new FormatException("The binary part of an Iceberg variant object must be an object.");
        }

        foreach (var field in fields)
        {
            var value = Merge(names, Part(field.Value), depth + 1, out var isMissing);
            if (!isMissing && !result.TryAdd(field.Key, value))
            {
                throw new FormatException("The binary and typed parts of an Iceberg variant object overlap.");
            }
        }

        return result;
    }

    /// <summary>Requires the record around a nested value.</summary>
    /// <param name="value">Stored nested value.</param>
    /// <returns>Binary and typed parts.</returns>
    /// <exception cref="FormatException">The nested value is not a record.</exception>
    private static IReadOnlyDictionary<string, object?> Part(object? value) =>
        value as IReadOnlyDictionary<string, object?> ?? throw new FormatException("A typed Iceberg variant field must be a record with a value.");

    /// <summary>Reads the field name dictionary.</summary>
    /// <param name="data">Variant metadata.</param>
    /// <returns>Field names by identifier.</returns>
    /// <exception cref="FormatException">The metadata is malformed.</exception>
    private static string[] ReadNames(ReadOnlySpan<byte> data)
    {
        var header = Take(ref data, 1)[0];
        if ((header & VersionMask) != 1)
        {
            throw new FormatException("The Iceberg variant metadata version is unsupported.");
        }

        var width = (header >> MetadataWidthShift) + 1;
        var count = ReadInteger(ref data, width);
        var offsets = Take(ref data, ((long)count + 1) * width);
        var names = new string[count];
        var start = ReadInteger(ref offsets, width);
        for (var index = 0; index < names.Length; index++)
        {
            var end = ReadInteger(ref offsets, width);
            names[index] = Decode(Slice(data, start, end));
            start = end;
        }

        return names;
    }

    /// <summary>Reads one binary value.</summary>
    /// <param name="names">Field names.</param>
    /// <param name="data">Value bytes. Later bytes can belong to a sibling.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>Scalar, dictionary or array.</returns>
    /// <exception cref="FormatException">The value is truncated, unsupported or too deep.</exception>
    private static object? ReadValue(string[] names, ReadOnlySpan<byte> data, int depth)
    {
        if (depth > MaximumDepth)
        {
            throw new FormatException("Iceberg variant nesting exceeds the supported depth.");
        }

        var header = Take(ref data, 1)[0];
        var detail = header >> BasicBits;
        return (header & BasicMask) switch
        {
            0 => ReadPrimitive((Primitive)detail, data),
            ShortText => Decode(Take(ref data, detail)),
            ObjectType => ReadObject(names, detail, data, depth),
            _ => ReadArray(names, detail, data, depth),
        };
    }

    /// <summary>Reads an object.</summary>
    /// <param name="names">Field names.</param>
    /// <param name="detail">Widths and count flag.</param>
    /// <param name="data">Object bytes.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>The fields.</returns>
    /// <exception cref="FormatException">An identifier, offset or name is invalid.</exception>
    private static Dictionary<string, object?> ReadObject(string[] names, int detail, ReadOnlySpan<byte> data, int depth)
    {
        var width = (detail & BasicMask) + 1;
        var identifierWidth = ((detail >> IdentifierShift) & BasicMask) + 1;
        var count = ReadInteger(ref data, (detail & LargeObject) == 0 ? 1 : WideSize);
        var identifiers = Take(ref data, (long)count * identifierWidth);
        var offsets = Take(ref data, (long)count * width);
        var size = ReadInteger(ref data, width);
        var values = Slice(data, 0, size);
        var starts = new int[count];
        for (var index = 0; index < count; index++)
        {
            starts[index] = ReadInteger(ref offsets, width);
        }

        // Every value ends before the next one starts. Shared bytes would let a small file expand without limit.
        int[] bounds = [.. starts, size];
        Array.Sort(bounds);
        if (new HashSet<int>(starts).Count != count)
        {
            throw new FormatException("The fields of an Iceberg variant object share a value.");
        }

        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var start in starts)
        {
            var identifier = ReadInteger(ref identifiers, identifierWidth);
            var end = bounds[Math.Min(Array.BinarySearch(bounds, start) + 1, count)];
            if (identifier >= names.Length || !result.TryAdd(names[identifier], ReadValue(names, Slice(values, start, end), depth + 1)))
            {
                throw new FormatException("An Iceberg variant object has an unknown or repeated field.");
            }
        }

        return result;
    }

    /// <summary>Reads an array.</summary>
    /// <param name="names">Field names.</param>
    /// <param name="detail">Width and count flag.</param>
    /// <param name="data">Array bytes.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>The elements.</returns>
    private static object?[] ReadArray(string[] names, int detail, ReadOnlySpan<byte> data, int depth)
    {
        var width = (detail & BasicMask) + 1;
        var count = ReadInteger(ref data, (detail & LargeArray) == 0 ? 1 : WideSize);
        var offsets = Take(ref data, ((long)count + 1) * width);
        var result = new object?[count];
        var start = ReadInteger(ref offsets, width);
        for (var index = 0; index < result.Length; index++)
        {
            var end = ReadInteger(ref offsets, width);
            result[index] = ReadValue(names, Slice(data, start, end), depth + 1);
            start = end;
        }

        return result;
    }

    /// <summary>Reads a primitive by its type identifier.</summary>
    /// <param name="type">Type identifier.</param>
    /// <param name="data">Value bytes.</param>
    /// <returns>The scalar.</returns>
    private static object? ReadPrimitive(Primitive type, ReadOnlySpan<byte> data) => type switch
    {
        Primitive.Null => null,
        Primitive.True => true,
        Primitive.False => false,
        Primitive.Binary => Take(ref data, ReadInteger(ref data, WideSize)).ToArray(),
        Primitive.Text => Decode(Take(ref data, ReadInteger(ref data, WideSize))),
        Primitive.Float => BinaryPrimitives.ReadSingleLittleEndian(Take(ref data, sizeof(float))),
        Primitive.Double => BinaryPrimitives.ReadDoubleLittleEndian(Take(ref data, sizeof(double))),
        Primitive.Uuid => new Guid(Take(ref data, WideNumberSize), true),
        _ => ReadNumber(type, data),
    };

    /// <summary>Reads integers and exact numbers.</summary>
    /// <param name="type">Type identifier.</param>
    /// <param name="data">Value bytes.</param>
    /// <returns>The scalar.</returns>
    private static object ReadNumber(Primitive type, ReadOnlySpan<byte> data) => type switch
    {
        Primitive.Int8 => (sbyte)Take(ref data, sizeof(sbyte))[0],
        Primitive.Int16 => BinaryPrimitives.ReadInt16LittleEndian(Take(ref data, sizeof(short))),
        Primitive.Int32 => BinaryPrimitives.ReadInt32LittleEndian(Take(ref data, sizeof(int))),
        Primitive.Int64 => ReadLong(data),
        Primitive.Decimal4 => ReadDecimal(Take(ref data, 1)[0], BinaryPrimitives.ReadInt32LittleEndian(Take(ref data, sizeof(int)))),
        Primitive.Decimal8 => ReadDecimal(Take(ref data, 1)[0], ReadLong(data)),
        Primitive.Decimal16 => ReadDecimal(Take(ref data, 1)[0], BinaryPrimitives.ReadInt128LittleEndian(Take(ref data, WideNumberSize))),
        _ => ReadTemporal(type, data),
    };

    /// <summary>Reads dates, times and timestamps.</summary>
    /// <param name="type">Type identifier.</param>
    /// <param name="data">Value bytes.</param>
    /// <returns>The scalar.</returns>
    /// <exception cref="FormatException">The type identifier is unknown.</exception>
    private static object ReadTemporal(Primitive type, ReadOnlySpan<byte> data) => type switch
    {
        Primitive.Date => DateOnly.FromDayNumber(checked(DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber + BinaryPrimitives.ReadInt32LittleEndian(Take(ref data, sizeof(int))))),
        Primitive.Time => new TimeOnly(checked(ReadLong(data) * TimeSpan.TicksPerMicrosecond)),
        Primitive.TimestampMicros => IcebergValue.Timestamp((Int128)ReadLong(data) * NanosecondsPerMicrosecond, false),
        Primitive.TimestampNanos => IcebergValue.Timestamp(ReadLong(data), false),
        Primitive.InstantMicros => Instant((Int128)ReadLong(data) * NanosecondsPerMicrosecond),
        Primitive.InstantNanos => Instant(ReadLong(data)),
        _ => throw new FormatException($"The Iceberg variant primitive type {(int)type} is unsupported."),
    };

    /// <summary>Creates an instant that stays distinct from a timestamp without a time zone.</summary>
    /// <param name="nanoseconds">Nanoseconds since the Unix epoch.</param>
    /// <returns>The instant.</returns>
    private static object Instant(Int128 nanoseconds) => IcebergValue.Timestamp(nanoseconds, true) is DateTime time ? new DateTimeOffset(time) : new NanosecondTimestamp(nanoseconds, true);

    /// <summary>Creates an exact number.</summary>
    /// <param name="scale">Fractional digits.</param>
    /// <param name="coefficient">Unscaled number.</param>
    /// <returns>The number.</returns>
    private static object ReadDecimal(int scale, Int128 coefficient)
    {
        var number = new ExactDecimal(coefficient, scale);
        return IcebergValue.Narrow(number, number.Precision);
    }

    /// <summary>Reads a 64-bit integer.</summary>
    /// <param name="data">Value bytes.</param>
    /// <returns>The integer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static long ReadLong(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadInt64LittleEndian(Take(ref data, sizeof(long)));

    /// <summary>Decodes strict UTF-8 text.</summary>
    /// <param name="data">Text bytes.</param>
    /// <returns>The text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Decode(ReadOnlySpan<byte> data) => Utf8.GetString(data);

    /// <summary>Consumes an unsigned little-endian integer.</summary>
    /// <param name="data">Remaining bytes.</param>
    /// <param name="width">Number of bytes, from one to four.</param>
    /// <returns>The integer.</returns>
    /// <exception cref="FormatException">The integer is larger than any valid size.</exception>
    private static int ReadInteger(ref ReadOnlySpan<byte> data, int width)
    {
        uint value = 0;
        var bytes = Take(ref data, width);
        for (var index = width - 1; index >= 0; index--)
        {
            value = (value << ByteBits) | bytes[index];
        }

        return value <= int.MaxValue ? (int)value : throw new FormatException("An Iceberg variant size is too large.");
    }

    /// <summary>Selects a checked range.</summary>
    /// <param name="data">Available bytes.</param>
    /// <param name="start">Inclusive start.</param>
    /// <param name="end">Exclusive end.</param>
    /// <returns>The range.</returns>
    /// <exception cref="FormatException">The range is outside the available bytes.</exception>
    private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> data, int start, int end) =>
        start <= end && end <= data.Length ? data[start..end] : throw new FormatException("An Iceberg variant offset is outside its value.");

    /// <summary>Consumes bytes after checking that they exist.</summary>
    /// <param name="data">Remaining bytes.</param>
    /// <param name="count">Required bytes.</param>
    /// <returns>The consumed bytes.</returns>
    /// <exception cref="FormatException">The variant is truncated.</exception>
    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> data, long count)
    {
        if (count > data.Length)
        {
            throw new FormatException("An Iceberg variant is truncated.");
        }

        var result = data[..(int)count];
        data = data[(int)count..];
        return result;
    }
}
