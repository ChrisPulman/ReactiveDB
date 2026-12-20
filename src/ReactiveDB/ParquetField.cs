// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes one optional column, or nested group, written by <see cref="Parquet"/>.</summary>
[System.Diagnostics.DebuggerDisplay("{Name} ({Kind})")]
public sealed class ParquetField
{
    /// <summary>Largest DECIMAL precision.</summary>
    private const int MaximumPrecision = 38;

    /// <summary>Initializes a new instance of the <see cref="ParquetField"/> class.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="kind">Field shape.</param>
    /// <param name="children">Child fields.</param>
    private ParquetField(string name, ParquetFieldKind kind, ParquetField[] children)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
        Kind = kind;
        Children = children;
    }

    /// <summary>Gets the field name.</summary>
    public string Name { get; }

    /// <summary>Gets the optional stable schema field identifier.</summary>
    public int? FieldId { get; private init; }

    /// <summary>Gets a value indicating whether the field is REQUIRED rather than OPTIONAL.</summary>
    public bool IsRequired { get; private init; }

    /// <summary>Gets the field shape.</summary>
    internal ParquetFieldKind Kind { get; }

    /// <summary>Gets the child fields: the LIST element, MAP key and value, or STRUCT fields.</summary>
    internal ParquetField[] Children { get; }

    /// <summary>Gets the exact CLR type of a scalar field.</summary>
    internal Type? ClrType { get; private init; }

    /// <summary>Gets the DECIMAL precision.</summary>
    internal int Precision { get; private init; }

    /// <summary>Gets the DECIMAL scale.</summary>
    internal int Scale { get; private init; }

    /// <summary>Gets the TIME or TIMESTAMP unit.</summary>
    internal ParquetTimeUnit Unit { get; private init; }

    /// <summary>Gets a value indicating whether a TIMESTAMP holds UTC instants.</summary>
    internal bool IsAdjustedToUtc { get; private init; }

    /// <summary>Creates a primitive column with an exact CLR type accepted by the dictionary schema overloads.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="type">bool, a signed or unsigned integer, float, double, string, byte[], Guid or DateOnly.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentException">The name is empty or the type is unsupported.</exception>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static ParquetField Scalar(string name, Type type)
    {
        _ = Parquet.WriteType(type);
        return new(name, ParquetFieldKind.Scalar, []) { ClrType = type };
    }

    /// <summary>Creates a DECIMAL column stored as INT32, INT64 or the narrowest FIXED_LEN_BYTE_ARRAY for its precision.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="precision">Digits, from 1 to 38.</param>
    /// <param name="scale">Fractional digits, from 0 to <paramref name="precision"/>.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The precision or scale is out of range.</exception>
    public static ParquetField Decimal(string name, int precision, int scale)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(precision, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(precision, MaximumPrecision);
        ArgumentOutOfRangeException.ThrowIfNegative(scale);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(scale, precision);
        return new(name, ParquetFieldKind.Decimal, []) { Precision = precision, Scale = scale };
    }

    /// <summary>Creates an INT64 TIMESTAMP column.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="unit">Stored resolution.</param>
    /// <param name="isAdjustedToUtc">True for UTC instants (TIMESTAMPTZ); false for wall-clock values (TIMESTAMP).</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The unit is undefined.</exception>
    public static ParquetField Timestamp(string name, ParquetTimeUnit unit, bool isAdjustedToUtc) =>
        new(name, ParquetFieldKind.Timestamp, []) { Unit = Defined(unit), IsAdjustedToUtc = isAdjustedToUtc };

    /// <summary>Creates a wall-clock TIME column for <see cref="TimeOnly"/> values.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="unit">Stored resolution; milliseconds use INT32 and finer units use INT64.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The unit is undefined.</exception>
    public static ParquetField Time(string name, ParquetTimeUnit unit) => new(name, ParquetFieldKind.Time, []) { Unit = Defined(unit) };

    /// <summary>Creates a three-level LIST group with an optional element.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="element">Element field, conventionally named <c>element</c>.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentNullException">The element is null.</exception>
    public static ParquetField List(string name, ParquetField element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return new(name, ParquetFieldKind.List, [element]);
    }

    /// <summary>Creates a three-level MAP group. The key is always written as REQUIRED.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="key">Key field, conventionally named <c>key</c>.</param>
    /// <param name="value">Value field, conventionally named <c>value</c>.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentException">The key and value share a name.</exception>
    /// <exception cref="ArgumentNullException">The key or value is null.</exception>
    public static ParquetField Map(string name, ParquetField key, ParquetField value)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        return new(name, ParquetFieldKind.Map, Distinct([key, value]));
    }

    /// <summary>Creates an optional STRUCT group.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="fields">Uniquely named child fields.</param>
    /// <returns>The field.</returns>
    /// <exception cref="ArgumentException">There are no fields or names repeat.</exception>
    /// <exception cref="ArgumentNullException">The list or a field is null.</exception>
    public static ParquetField Struct(string name, IReadOnlyList<ParquetField> fields) =>
        new(name, ParquetFieldKind.Struct, Distinct(fields));

    /// <summary>Returns a REQUIRED copy of this field. Writing a null value to it throws <see cref="ArgumentException"/>.</summary>
    /// <returns>The required field.</returns>
    public ParquetField AsRequired() =>
        new(Name, Kind, Children) { ClrType = ClrType, Precision = Precision, Scale = Scale, Unit = Unit, IsAdjustedToUtc = IsAdjustedToUtc, IsRequired = true, FieldId = FieldId };

    /// <summary>Returns a copy carrying a stable Parquet schema field identifier.</summary>
    /// <param name="fieldId">Signed 32-bit identifier encoded in the schema.</param>
    /// <returns>A copy preserving the field shape and requiredness.</returns>
    public ParquetField WithFieldId(int fieldId) =>
        new(Name, Kind, Children) { ClrType = ClrType, Precision = Precision, Scale = Scale, Unit = Unit, IsAdjustedToUtc = IsAdjustedToUtc, IsRequired = IsRequired, FieldId = fieldId };

    /// <summary>Validates a nonempty uniquely named field list.</summary>
    /// <param name="fields">Fields to copy.</param>
    /// <returns>A detached array.</returns>
    /// <exception cref="ArgumentException">There are no fields or names repeat.</exception>
    /// <exception cref="ArgumentNullException">The list or a field is null.</exception>
    internal static ParquetField[] Distinct(IReadOnlyList<ParquetField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count == 0)
        {
            throw new ArgumentException("At least one field is required.", nameof(fields));
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var result = new ParquetField[fields.Count];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = fields[index] ?? throw new ArgumentNullException(nameof(fields));
            if (!names.Add(result[index].Name))
            {
                throw new ArgumentException("Field names must be unique.", nameof(fields));
            }
        }

        return result;
    }

    /// <summary>Validates a time unit.</summary>
    /// <param name="unit">Unit to check.</param>
    /// <returns>The unit.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The unit is undefined.</exception>
    private static ParquetTimeUnit Defined(ParquetTimeUnit unit) =>
        Enum.IsDefined(unit) ? unit : throw new ArgumentOutOfRangeException(nameof(unit));
}
