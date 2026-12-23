// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Arrow IPC schema decoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Maximum number of fields across the complete schema.</summary>
    internal const int MaximumFields = 65_536;

    /// <summary>Schema table endianness field.</summary>
    private const int SchemaEndiannessField = 0;

    /// <summary>Schema table fields vector.</summary>
    private const int SchemaFieldsField = 1;

    /// <summary>Field table name.</summary>
    private const int FieldNameField = 0;

    /// <summary>Field table nullability.</summary>
    private const int FieldNullableField = 1;

    /// <summary>Field table type union type.</summary>
    private const int FieldTypeTypeField = 2;

    /// <summary>Field table type union value.</summary>
    private const int FieldTypeField = 3;

    /// <summary>Field table dictionary encoding.</summary>
    private const int FieldDictionaryField = 4;

    /// <summary>Field table children vector.</summary>
    private const int FieldChildrenField = 5;

    /// <summary>Int table bit width.</summary>
    private const int IntBitWidthField = 0;

    /// <summary>Int table signedness.</summary>
    private const int IntSignedField = 1;

    /// <summary>Type union value for Int.</summary>
    private const byte IntType = 2;

    /// <summary>Type union value for FloatingPoint.</summary>
    private const byte FloatingPointType = 3;

    /// <summary>FloatingPoint table precision field.</summary>
    private const int FloatingPointPrecisionField = 0;

    /// <summary>Precision enumeration value for IEEE 754 binary16.</summary>
    private const short HalfPrecision = 0;

    /// <summary>Precision enumeration value for IEEE 754 binary64.</summary>
    private const short DoublePrecision = 2;

    /// <summary>Byte width of a binary16 value; each higher precision doubles it.</summary>
    private const int HalfWidth = 2;

    /// <summary>Type union value for Binary.</summary>
    private const byte BinaryType = 4;

    /// <summary>Type union value for Utf8.</summary>
    private const byte Utf8Type = 5;

    /// <summary>Type union value for Bool.</summary>
    private const byte BoolType = 6;

    /// <summary>Arrow Date union tag.</summary>
    private const byte DateType = 8;

    /// <summary>Arrow Time union tag.</summary>
    private const byte TimeType = 9;

    /// <summary>Arrow Timestamp union tag.</summary>
    private const byte TimestampType = 10;

    /// <summary>Arrow Duration union tag.</summary>
    private const byte DurationType = 18;

    /// <summary>Fixed-size binary union tag.</summary>
    private const byte FixedSizeBinaryType = 15;

    /// <summary>Large binary union tag.</summary>
    private const byte LargeBinaryType = 19;

    /// <summary>Large UTF-8 union tag.</summary>
    private const byte LargeUtf8Type = 20;

    /// <summary>Binary view union tag.</summary>
    private const byte BinaryViewType = 23;

    /// <summary>UTF-8 view union tag.</summary>
    private const byte Utf8ViewType = 24;

    /// <summary>Nanoseconds are the finest Arrow time unit.</summary>
    private const short NanosecondUnit = 3;

    /// <summary>Microsecond resolution for timestamp and duration output.</summary>
    private const short MicrosecondUnit = 2;

    /// <summary>Number of nanoseconds in a CLR tick.</summary>
    private const int NanosPerTick = 100;

    /// <summary>Bits per byte.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Maximum supported integer width in bits.</summary>
    private const int MaximumIntegerBits = 64;

    /// <summary>Arrow type union names, indexed by type identifier.</summary>
    private static readonly string[] TypeNames =
    [
        "NONE", "Null", "Int", "FloatingPoint", "Binary", "Utf8", "Bool", "Decimal", "Date", "Time", "Timestamp", "Interval", "List",
        "Struct", "Union", "FixedSizeBinary", "FixedSizeList", "Map", "Duration", "LargeBinary", "LargeUtf8", "LargeList", "RunEndEncoded",
        "BinaryView", "Utf8View", "ListView", "LargeListView",
    ];

    /// <summary>Reads the supported top-level fields of a schema message.</summary>
    /// <param name="schema">The schema table.</param>
    /// <returns>Fields in schema order.</returns>
    /// <exception cref="FormatException">The schema is malformed.</exception>
    /// <exception cref="NotSupportedException">The schema uses an unsupported feature.</exception>
    private static ArrowIpcField[] ReadSchema(ArrowFlatTable schema)
    {
        if (schema.ReadInt16(SchemaEndiannessField) != 0)
        {
            throw new NotSupportedException("Big-endian Arrow IPC streams are not supported.");
        }

        var (start, count) = schema.ReadVector(SchemaFieldsField, ArrowFlatTable.OffsetSize);
        if (count > MaximumFields)
        {
            throw new FormatException("The Arrow schema has too many fields.");
        }

        var remainingFields = MaximumFields - count;
        var fields = new ArrowIpcField[count];
        var names = new HashSet<string>(count, StringComparer.Ordinal);
        for (var index = 0; index < count; index++)
        {
            fields[index] = ReadField(schema.ReadVectorTable(start, index), 0, false, ref remainingFields);
            if (!names.Add(fields[index].Name))
            {
                throw new NotSupportedException($"Duplicate Arrow field name '{fields[index].Name}' is not supported.");
            }
        }

        return fields;
    }

    /// <summary>Reads one supported field description.</summary>
    /// <param name="field">The field table.</param>
    /// <param name="depth">Number of containing nested fields.</param>
    /// <param name="insideNested">Whether dictionary encodings are prohibited by a parent.</param>
    /// <param name="remainingFields">Remaining schema field budget.</param>
    /// <returns>The field description.</returns>
    /// <exception cref="FormatException">The field is malformed.</exception>
    /// <exception cref="NotSupportedException">The field type or encoding is unsupported.</exception>
    private static ArrowIpcField ReadField(ArrowFlatTable field, int depth, bool insideNested, ref int remainingFields)
    {
        var name = field.ReadString(FieldNameField) ?? string.Empty;
        var typeType = field.ReadByte(FieldTypeTypeField);
        if (IsNestedType(typeType))
        {
            return ReadNestedField(field, name, typeType, depth, ref remainingFields);
        }

        if (insideNested && field.ReadTable(FieldDictionaryField) is not null)
        {
            throw new NotSupportedException($"Dictionary encoding within nested Arrow field '{name}' is not supported.");
        }

        var result = ReadPrimitive(field, name, typeType);
        if (field.ReadVector(FieldChildrenField, ArrowFlatTable.OffsetSize).Count != 0)
        {
            throw new FormatException($"Primitive Arrow field '{name}' has child fields.");
        }

        if (field.ReadTable(FieldDictionaryField) is { } dictionary)
        {
            var index = dictionary.ReadTable(1) is { } type ? ReadInteger(type, name) : (Width: sizeof(int), Signed: true, Floating: false);
            result = result with { DictionaryId = dictionary.ReadInt64(0), IndexWidth = index.Width, IndexSigned = index.Signed };
        }

        return result;
    }

    /// <summary>Reads a primitive value descriptor.</summary>
    /// <param name="field">Field metadata.</param>
    /// <param name="name">Field name.</param>
    /// <param name="typeType">Union tag.</param>
    /// <returns>The value descriptor.</returns>
    /// <exception cref="NotSupportedException">Unsupported union tag.</exception>
    private static ArrowIpcField ReadPrimitive(ArrowFlatTable field, string name, byte typeType)
    {
        if (typeType is DecimalType or IntervalType or NullType)
        {
            return ReadScalarType(field, name, typeType);
        }

        var temporal = IsTemporalType(typeType);
        var metadata = temporal ? ReadTemporalType(field, typeType, name) : default;
        var (width, signed, floating) = temporal ? (metadata.Width, true, false) : ReadPrimitiveWidth(field, name, typeType);

        return new(name, field.ReadBool(FieldNullableField), width, signed, floating)
        {
            TemporalKind = temporal ? typeType : (byte)0,
            Unit = metadata.Unit,
            TimeZone = metadata.Zone,
            LargeOffsets = typeType is LargeBinaryType or LargeUtf8Type,
            IsView = typeType is BinaryViewType or Utf8ViewType,
            FixedBinaryWidth = typeType == FixedSizeBinaryType ? ReadFixedBinaryWidth(field.ReadTable(FieldTypeField), name) : null,
        };
    }

    /// <summary>Reads physical metadata for non-temporal primitive types.</summary>
    /// <param name="field">Field metadata.</param>
    /// <param name="name">Field name.</param>
    /// <param name="typeType">Type union tag.</param>
    /// <returns>Physical width, signedness and floating-point flag.</returns>
    /// <exception cref="NotSupportedException">The type union tag is unsupported.</exception>
    private static (int Width, bool Signed, bool Floating) ReadPrimitiveWidth(ArrowFlatTable field, string name, byte typeType) => typeType switch
    {
        IntType => ReadInteger(field.ReadTable(FieldTypeField), name),
        FloatingPointType => ReadFloatingPoint(field.ReadTable(FieldTypeField), name),
        Utf8Type or LargeUtf8Type or Utf8ViewType => (ArrowIpcField.Utf8Width, false, false),
        BinaryType or LargeBinaryType or FixedSizeBinaryType or BinaryViewType => (ArrowIpcField.BinaryWidth, false, false),
        BoolType => (ArrowIpcField.BooleanWidth, false, false),
        _ => throw new NotSupportedException(
            $"Arrow type {(typeType < TypeNames.Length ? TypeNames[typeType] : typeType.ToString(System.Globalization.CultureInfo.InvariantCulture))} for field '{name}' is not supported."),
    };

    /// <summary>Resolves temporal widths and defaults from the IPC type table.</summary>
    /// <param name="field">Field metadata.</param>
    /// <param name="kind">Temporal union tag.</param>
    /// <param name="name">Field name for errors.</param>
    /// <returns>Physical byte width, unit and optional time zone.</returns>
    /// <exception cref="FormatException">Required metadata is absent or inconsistent.</exception>
    private static (int Width, short Unit, string? Zone) ReadTemporalType(ArrowFlatTable field, byte kind, string name)
    {
        var table = field.ReadTable(FieldTypeField) ?? throw new FormatException($"Missing temporal type for '{name}'.");
        var unit = table.ReadInt16(0, kind == TimestampType ? (short)0 : (short)1);
        if (unit < 0 || unit > (kind == DateType ? 1 : NanosecondUnit))
        {
            throw new FormatException($"Invalid temporal unit for '{name}'.");
        }

        var width = TemporalWidth(kind, unit);
        if (kind == TimeType && table.ReadInt32(1, sizeof(int) * BitsPerByte) != width * BitsPerByte)
        {
            throw new FormatException($"Invalid time width for '{name}'.");
        }

        return (width, unit, kind == TimestampType ? table.ReadString(1) : null);
    }

    /// <summary>Determines the physical width of a validated temporal type.</summary>
    /// <param name="kind">Temporal tag.</param>
    /// <param name="unit">Time unit.</param>
    /// <returns>The byte width.</returns>
    private static int TemporalWidth(byte kind, short unit)
    {
        var narrow = kind == DateType ? unit == 0 : kind == TimeType && unit <= 1;
        return narrow ? sizeof(int) : sizeof(long);
    }

    /// <summary>Identifies temporal descriptors.</summary>
    /// <param name="kind">Arrow union tag.</param>
    /// <returns>Whether the tag carries temporal metadata.</returns>
    private static bool IsTemporalType(byte kind) => kind is DateType or TimeType or TimestampType or DurationType;

    /// <summary>Reads a nonnegative fixed binary width.</summary>
    /// <param name="type">The type table.</param>
    /// <param name="name">The field name.</param>
    /// <returns>The byte width.</returns>
    /// <exception cref="FormatException">The table is absent or width is negative.</exception>
    private static int ReadFixedBinaryWidth(ArrowFlatTable? type, string name) =>
        type is { } table && table.ReadInt32(0) is var width && width >= 0
            ? width
            : throw new FormatException($"Invalid Arrow fixed binary width for field {name}.");

    /// <summary>Reads a supported integer type.</summary>
    /// <param name="type">The Int table.</param>
    /// <param name="name">The field name for diagnostics.</param>
    /// <returns>The byte width, signedness and a false floating-point flag.</returns>
    /// <exception cref="FormatException">The integer type is malformed.</exception>
    private static (int Width, bool Signed, bool Floating) ReadInteger(ArrowFlatTable? type, string name) =>
        type is { } table && table.ReadInt32(IntBitWidthField) is var bits && bits is >= BitsPerByte and <= MaximumIntegerBits && int.IsPow2(bits)
            ? (bits / BitsPerByte, table.ReadBool(IntSignedField), false)
            : throw new FormatException($"Invalid Arrow integer type for field '{name}'.");

    /// <summary>Reads a HALF, SINGLE or DOUBLE floating-point type.</summary>
    /// <param name="type">The FloatingPoint table.</param>
    /// <param name="name">The field name for diagnostics.</param>
    /// <returns>The 2, 4 or 8 byte width, a false signedness flag and a true floating-point flag.</returns>
    /// <exception cref="FormatException">The table is absent or its precision is not HALF, SINGLE or DOUBLE.</exception>
    private static (int Width, bool Signed, bool Floating) ReadFloatingPoint(ArrowFlatTable? type, string name) =>
        type is { } table && table.ReadInt16(FloatingPointPrecisionField) is var precision && precision is >= HalfPrecision and <= DoublePrecision
            ? (HalfWidth << precision, false, true)
            : throw new FormatException($"Invalid Arrow floating-point precision for field '{name}'.");
}
