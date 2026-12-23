// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Encodes one ORC column into its stripe streams.</summary>
internal sealed partial class OrcWriterColumn
{
    /// <summary>Exclusive significand limits for each supported decimal precision.</summary>
    private static readonly BigInteger[] DecimalLimits = CreateDecimalLimits();

    /// <summary>Packs trailing decimal zeros using the ORC timestamp fraction encoding.</summary>
    /// <param name="nanoseconds">A validated nanosecond fraction.</param>
    /// <returns>Unsigned packed fraction.</returns>
    private static ulong PackNanoseconds(int nanoseconds)
    {
        const int minimumZeros = 2;
        const int zeroBits = 3;
        const int radix = 10;
        if (nanoseconds == 0)
        {
            return 0;
        }

        var remaining = nanoseconds;
        var zeros = 0;
        while (remaining % radix == 0)
        {
            remaining /= radix;
            zeros++;
        }

        return zeros < minimumZeros ? (ulong)nanoseconds << zeroBits : ((ulong)remaining << zeroBits) | (uint)(zeros - 1);
    }

    /// <summary>Constructs decimal powers of ten through the maximum precision.</summary>
    /// <returns>Exclusive limits indexed by precision.</returns>
    private static BigInteger[] CreateDecimalLimits()
    {
        const int radix = 10;
        const int maximumPrecision = 38;
        var limits = new BigInteger[maximumPrecision + 1];
        limits[0] = BigInteger.One;
        for (var index = 1; index < limits.Length; index++)
        {
            limits[index] = limits[index - 1] * radix;
        }

        return limits;
    }

    /// <summary>Writes a validated decimal significand and scale.</summary>
    /// <param name="value">Exact decimal value.</param>
    /// <exception cref="InvalidDataException">The value does not fit the column declaration.</exception>
    private void WriteDecimal(OrcDecimal value)
    {
        if (value.Scale != _column.Scale || BigInteger.Abs(value.UnscaledValue) >= DecimalLimits[_column.Precision])
        {
            throw new InvalidDataException("Decimal value does not match the declared scale or precision.");
        }

        const int maximumBytes = 19;
        const int payloadBits = 7;
        const int payloadMask = 127;
        const byte continuation = 128;
        var number = value.UnscaledValue.Sign < 0
            ? ((-value.UnscaledValue) << 1) - BigInteger.One
            : value.UnscaledValue << 1;
        Span<byte> buffer = stackalloc byte[maximumBytes];
        var length = 0;
        do
        {
            var current = (byte)(number & payloadMask);
            number >>= payloadBits;
            if (!number.IsZero)
            {
                current |= continuation;
            }

            buffer[length] = current;
            length++;
        }
        while (!number.IsZero);

        _data.Raw(buffer[..length]);
        _secondary.Signed(value.Scale);
    }

    /// <summary>Writes timestamp seconds and the compact nanosecond fraction.</summary>
    /// <param name="value">Exact timestamp value.</param>
    /// <exception cref="InvalidDataException">The timestamp does not match the declared kind or timezone.</exception>
    private void WriteTimestamp(OrcTimestamp value)
    {
        const uint nanosPerSecond = 1_000_000_000U;
        var instant = _column.Kind == OrcColumnKind.TimestampInstant;
        if (value.IsInstant != instant || (uint)value.Nanoseconds >= nanosPerSecond
            || (instant ? value.WriterTimeZone is not null : !string.Equals(value.WriterTimeZone, "UTC", StringComparison.Ordinal)))
        {
            throw new InvalidDataException("Timestamp value does not match the declared kind, timezone or nanosecond range.");
        }

        _data.Signed(value.SecondsSince2015);
        _secondary.Unsigned(PackNanoseconds(value.Nanoseconds));
    }
}
