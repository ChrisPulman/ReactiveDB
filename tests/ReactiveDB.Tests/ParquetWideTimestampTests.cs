// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks wide timestamp wire values independently of the writer.</summary>
public sealed class ParquetWideTimestampTests
{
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
            await Assert.That(() => Parquet.ReadConvertTimestamp(field, physical, [overflow])).Throws<FormatException>();
            field[2] = 1;
            await Assert.That(() => Parquet.ReadConvertTimestamp(field, physical, [])).Throws<FormatException>();
        }
    }
}
