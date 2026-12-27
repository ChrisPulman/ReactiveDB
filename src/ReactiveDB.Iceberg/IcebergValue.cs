// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Converts decoded file values to the logical type of their column.</summary>
internal static class IcebergValue
{
    /// <summary>Largest precision that a framework decimal always holds.</summary>
    private const int FrameworkPrecision = 28;

    /// <summary>Bytes of a universally unique identifier.</summary>
    private const int UuidSize = 16;

    /// <summary>Scalar converters that return null for an incompatible physical type.</summary>
    private static readonly FrozenDictionary<IcebergTypeKind, Func<object, IcebergType, object?>> Converters = new Dictionary<IcebergTypeKind, Func<object, IcebergType, object?>>
    {
        [IcebergTypeKind.Boolean] = static (value, _) => value as bool?,
        [IcebergTypeKind.Int] = static (value, _) => value as int?,
        [IcebergTypeKind.Long] = static (value, _) => value is int or long ? Convert.ToInt64(value, CultureInfo.InvariantCulture) : null,
        [IcebergTypeKind.Float] = static (value, _) => value as float?,
        [IcebergTypeKind.Double] = static (value, _) => value is float or double ? Convert.ToDouble(value, CultureInfo.InvariantCulture) : null,
        [IcebergTypeKind.Decimal] = ReadDecimal,
        [IcebergTypeKind.Date] = static (value, _) => value as DateOnly?,
        [IcebergTypeKind.Time] = static (value, _) => value as TimeOnly?,
        [IcebergTypeKind.Timestamp] = static (value, _) => ReadTimestamp(value, false),
        [IcebergTypeKind.TimestampUtc] = static (value, _) => ReadTimestamp(value, true),
        [IcebergTypeKind.Text] = static (value, _) => value as string,
        [IcebergTypeKind.Uuid] = static (value, _) => value is byte[] { Length: UuidSize } bytes ? new Guid(bytes, true) : value as Guid?,
        [IcebergTypeKind.Fixed] = static (value, type) => value is byte[] bytes && bytes.Length == type.Size ? bytes : null,
        [IcebergTypeKind.Binary] = static (value, _) => value as byte[],
        [IcebergTypeKind.Variant] = static (value, _) => IcebergVariant.Read(value),
    }.ToFrozenDictionary();

    /// <summary>Converts one non-null scalar, including the type promotions of schema evolution.</summary>
    /// <param name="value">Decoded value.</param>
    /// <param name="field">Schema field.</param>
    /// <returns>The logical value.</returns>
    /// <exception cref="FormatException">The physical type cannot be read as the logical type.</exception>
    internal static object Read(object value, IcebergField field)
    {
        object? result;
        try
        {
            result = Converters.GetValueOrDefault(field.Type.Kind)?.Invoke(value, field.Type);
        }
        catch (Exception error) when (error is OverflowException or ArgumentException)
        {
            throw new FormatException($"An Iceberg data file stores a value outside the supported range in the field '{field.Name}'.", error);
        }

        return result ?? throw new FormatException($"An Iceberg data file stores the field '{field.Name}' with a type that cannot be read as {field.Type.Kind}.");
    }

    /// <summary>Uses a framework decimal whenever the column precision fits.</summary>
    /// <param name="value">Exact number.</param>
    /// <param name="precision">Column precision.</param>
    /// <returns>The number.</returns>
    internal static object Narrow(ExactDecimal value, int precision) => precision <= FrameworkPrecision ? (decimal)value : value;

    /// <summary>Creates a timestamp, keeping values below the framework resolution exact.</summary>
    /// <param name="nanoseconds">Nanoseconds since the Unix epoch.</param>
    /// <param name="isUtc">Whether the value is an instant.</param>
    /// <returns>A framework timestamp, or an exact nanosecond timestamp.</returns>
    internal static object Timestamp(Int128 nanoseconds, bool isUtc)
    {
        var ticks = nanoseconds / TimeSpan.NanosecondsPerTick;
        return ticks * TimeSpan.NanosecondsPerTick == nanoseconds
            ? new DateTime(checked((long)ticks + DateTime.UnixEpoch.Ticks), isUtc ? DateTimeKind.Utc : DateTimeKind.Unspecified)
            : new NanosecondTimestamp(nanoseconds, isUtc);
    }

    /// <summary>Reads the decimal representations of the three file formats.</summary>
    /// <param name="value">Decoded value.</param>
    /// <param name="type">Column type.</param>
    /// <returns>The number, or null for another physical type.</returns>
    private static object? ReadDecimal(object value, IcebergType type) => value switch
    {
        decimal or ExactDecimal => value,
        AvroDecimal avro => Narrow(new((Int128)avro.UnscaledValue, avro.Scale), type.Size),
        OrcDecimal orc => Narrow(new((Int128)orc.UnscaledValue, orc.Scale), type.Size),
        _ => null,
    };

    /// <summary>Reads the timestamp representations of the three file formats and promoted dates.</summary>
    /// <param name="value">Decoded value.</param>
    /// <param name="isUtc">Whether the column stores instants.</param>
    /// <returns>The timestamp, or null for another physical type.</returns>
    private static object? ReadTimestamp(object value, bool isUtc) => value switch
    {
        DateTime clock => DateTime.SpecifyKind(clock, isUtc ? DateTimeKind.Utc : DateTimeKind.Unspecified),
        NanosecondTimestamp exact => Timestamp(exact.NanosecondsSinceUnixEpoch, isUtc),
        AvroNanoseconds avro => Timestamp(avro.Value, isUtc),
        OrcTimestamp orc => Timestamp(IcebergTimestamp.From(orc).NanosecondsSinceUnixEpoch, isUtc),
        DateOnly date when !isUtc => date.ToDateTime(TimeOnly.MinValue),
        _ => null,
    };
}
