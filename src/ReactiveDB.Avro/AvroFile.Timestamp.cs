// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads and writes supported Avro logical timestamps.</summary>
public static partial class AvroFile
{
    /// <summary>Number of .NET ticks in a microsecond.</summary>
    private const long TicksPerMicrosecond = 10;

    /// <summary>Resolves supported timestamp annotations on a physical long.</summary>
    /// <param name="name">Avro logical type name.</param>
    /// <param name="kind">Physical Avro type name.</param>
    /// <returns>Conversion pair, or null for an unrecognized or invalid annotation.</returns>
    private static Logical? TimestampLogical(string name, string kind) => kind == "long"
        ? name switch
        {
            "timestamp-millis" => Timestamp(TimeSpan.TicksPerMillisecond, DateTimeKind.Utc),
            "timestamp-micros" => Timestamp(TicksPerMicrosecond, DateTimeKind.Utc),
            "local-timestamp-millis" => Timestamp(TimeSpan.TicksPerMillisecond, DateTimeKind.Unspecified),
            "local-timestamp-micros" => Timestamp(TicksPerMicrosecond, DateTimeKind.Unspecified),
            "timestamp-nanos" or "local-timestamp-nanos" => CodecFor(ReadInt64, static value => new AvroNanoseconds(value), static value => EncodeNanoseconds(value)),
            _ => null,
        }
        : null;

    /// <summary>Creates checked timestamp conversions at the requested precision.</summary>
    /// <param name="ticksPerUnit">Number of ticks per encoded unit.</param>
    /// <param name="kind">Required CLR timestamp kind.</param>
    /// <returns>Conversions between the physical long and DateTime.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Logical Timestamp(long ticksPerUnit, DateTimeKind kind) =>
        CodecFor(ReadInt64, value => DecodeTimestamp(value, ticksPerUnit, kind), value => EncodeTimestamp(value, ticksPerUnit, kind));

    /// <summary>Decodes an epoch-relative timestamp without overflow or precision loss.</summary>
    /// <param name="value">Physical timestamp count.</param>
    /// <param name="ticksPerUnit">Ticks per encoded unit.</param>
    /// <param name="kind">CLR timestamp kind.</param>
    /// <returns>Decoded timestamp.</returns>
    /// <exception cref="InvalidDataException">The timestamp is outside the DateTime range.</exception>
    private static DateTime DecodeTimestamp(long value, long ticksPerUnit, DateTimeKind kind)
    {
        var ticks = ((Int128)value * ticksPerUnit) + DateTime.UnixEpoch.Ticks;
        if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks)
        {
            throw new InvalidDataException("Avro timestamp is outside the DateTime range.");
        }

        return new((long)ticks, kind);
    }

    /// <summary>Encodes a timestamp only when its kind and precision match the schema.</summary>
    /// <param name="value">Logical value.</param>
    /// <param name="ticksPerUnit">Ticks per encoded unit.</param>
    /// <param name="kind">Required CLR timestamp kind.</param>
    /// <returns>Signed epoch-relative count.</returns>
    /// <exception cref="InvalidDataException">The value has the wrong type, kind or precision.</exception>
    private static long EncodeTimestamp(object? value, long ticksPerUnit, DateTimeKind kind)
    {
        if (value is not DateTime timestamp || timestamp.Kind != kind)
        {
            throw new InvalidDataException("Avro timestamp requires a DateTime of the declared kind.");
        }

        var ticks = timestamp.Ticks - DateTime.UnixEpoch.Ticks;
        if (ticks % ticksPerUnit != 0)
        {
            throw new InvalidDataException("Avro timestamp would lose precision.");
        }

        return ticks / ticksPerUnit;
    }

    /// <summary>Encodes a lossless nanosecond wrapper.</summary>
    /// <param name="value">Logical value.</param>
    /// <returns>Signed physical count.</returns>
    /// <exception cref="InvalidDataException">The value is not an AvroNanoseconds.</exception>
    private static long EncodeNanoseconds(object? value) => value is AvroNanoseconds nanos
        ? nanos.Value
        : throw new InvalidDataException("Avro nanosecond timestamp requires AvroNanoseconds.");
}
