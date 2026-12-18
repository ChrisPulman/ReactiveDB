// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks wide timestamp wire values independently of the writer.</summary>
public sealed class ParquetWideTimestampTests
{
    /// <summary>Preserves independently specified raw counts and units.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task RawCounts()
    {
        const int logical = 10;
        const int timestamp = 8;
        const int physical = 2;
        const int nanos = 3;
        const int nanosPerMicrosecond = 1000;
        const int nanosPerMillisecond = 1_000_000;
        foreach (var utc in new[] { false, true })
        {
            for (var unit = 1; unit <= nanos; unit++)
            {
                var field = new Dictionary<int, object>
                {
                    [logical] = new Dictionary<int, object> { [timestamp] = new Dictionary<int, object> { [1] = utc, [2] = new Dictionary<int, object> { [unit] = new Dictionary<int, object>() } } },
                };
                foreach (var raw in new[] { long.MinValue, long.MaxValue })
                {
                    object?[] values = [raw];
                    await Assert.That(Parquet.ReadConvertTimestamp(field, physical, values)).IsTrue();
                    var multiplier = unit switch { 1 => nanosPerMillisecond, physical => nanosPerMicrosecond, _ => 1 };
                    await Assert.That(values[0]).IsEqualTo(new NanosecondTimestamp((Int128)raw * multiplier, utc));
                }
            }
        }
    }

    /// <summary>Checks the full calendar and carrier rejection.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task WideCalendar()
    {
        const int width = 12;
        const int physical = 7;
        const int logical = 10;
        const int timestamp = 8;
        const int nanos = 3;
        const int bits = 8;
        const int nanosPerTick = 100;
        foreach (var utc in new[] { true, false })
        {
            var field = new Dictionary<int, object>
            {
                [2] = width,
                [logical] = new Dictionary<int, object> { [timestamp] = new Dictionary<int, object> { [1] = utc, [2] = new Dictionary<int, object> { [nanos] = new Dictionary<int, object>() } } },
            };
            foreach (var expected in new[] { DateTime.MinValue, DateTime.UnixEpoch, DateTime.MaxValue })
            {
                var count = ((Int128)expected.Ticks - DateTime.UnixEpoch.Ticks) * nanosPerTick;
                var bytes = new byte[width];
                for (var index = 0; index < width; index++)
                {
                    bytes[index] = (byte)(count & byte.MaxValue);
                    count >>= bits;
                }

                object?[] values = [bytes, null];
                await Assert.That(Parquet.ReadConvertTimestamp(field, physical, values)).IsTrue();
                await Assert.That(((DateTime)values[0]!).Ticks).IsEqualTo(expected.Ticks);
                await Assert.That(((DateTime)values[0]!).Kind).IsEqualTo(utc ? DateTimeKind.Utc : DateTimeKind.Unspecified);
                await Assert.That(values[1]).IsNull();
            }

            await Assert.That(() => Parquet.ReadConvertTimestamp(field, physical, [new byte[1]])).Throws<FormatException>();
            await Assert.That(() => Parquet.ReadConvertTimestamp(field, physical, [1L])).Throws<FormatException>();
            var overflow = new byte[width];
            overflow[^1] = (byte)sbyte.MaxValue;
            object?[] wide = [overflow];
            await Assert.That(Parquet.ReadConvertTimestamp(field, physical, wide)).IsTrue();
            await Assert.That(wide[0]).IsTypeOf<NanosecondTimestamp>();
            field[2] = 1;
            await Assert.That(() => Parquet.ReadConvertTimestamp(field, physical, [])).Throws<FormatException>();
        }
    }
}
