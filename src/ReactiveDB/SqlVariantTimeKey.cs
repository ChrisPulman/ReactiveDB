// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Writes exact sortable temporal payloads within their category.</summary>
internal static class SqlVariantTimeKey
{
    /// <summary>Writes a fixed length temporal ordering key.</summary>
    /// <param name="writer">Destination buffer.</param>
    /// <param name="value">Supported temporal value.</param>
    /// <exception cref="ArgumentException">The value is not a supported temporal scalar.</exception>
    internal static void Write(ArrayBufferWriter<byte> writer, object value)
    {
        const int PayloadLength = 17;
        const byte positiveInfinity = 2;
        var rank = (byte)1;
        Int128 count;
        if (value is SqlExtendedTemporal extended && extended.IsInfinite)
        {
            rank = extended.Count < 0 ? (byte)0 : positiveInfinity;
            count = 0;
        }
        else
        {
            count = value switch
            {
                DateOnly date => (Int128)(date.DayNumber - SqlExtendedTemporal.UnixDayNumber) * SqlExtendedTemporal.NanosPerDay,
                DateTime date => (Int128)(date.Ticks - DateTime.UnixEpoch.Ticks) * SqlExtendedTemporal.NanosPerTick,
                DateTimeOffset date => (Int128)(date.UtcDateTime.Ticks - DateTime.UnixEpoch.Ticks) * SqlExtendedTemporal.NanosPerTick,
                TimeOnly time => (Int128)time.Ticks * SqlExtendedTemporal.NanosPerTick,
                TimeSpan interval => (Int128)interval.Ticks * SqlExtendedTemporal.NanosPerTick,
                NanosecondTimestamp timestamp => timestamp.NanosecondsSinceUnixEpoch,
                SqlExtendedTemporal temporal => temporal.Nanoseconds,
                _ => throw new ArgumentException("Unsupported temporal scalar.", nameof(value)),
            };
        }

        var destination = writer.GetSpan(PayloadLength);
        destination[0] = rank;
        var bits = unchecked((UInt128)count) ^ ((UInt128)1 << 127);
        for (var index = PayloadLength - 1; index > 0; index--)
        {
            destination[index] = (byte)(bits & byte.MaxValue);
            bits >>= 8;
        }

        writer.Advance(PayloadLength);
    }
}
