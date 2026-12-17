// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks epoch unit conversions and their inverse operations.</summary>
public sealed class EpochTests
{
    /// <summary>Milliseconds in twelve thirty-day months.</summary>
    private const long IntervalMilliseconds = 31_104_000_000;

    /// <summary>Microseconds in twelve thirty-day months.</summary>
    private const long IntervalMicroseconds = 31_104_000_000_000;

    /// <summary>Nanoseconds in twelve thirty-day months.</summary>
    private const long IntervalNanoseconds = 31_104_000_000_000_000;

    /// <summary>Seconds in one mean Julian year.</summary>
    private const double YearSeconds = 31_557_600;

    /// <summary>Half a second.</summary>
    private const double Half = 0.5;

    /// <summary>One and a half seconds.</summary>
    private const double OneAndHalf = 1.5;

    /// <summary>Reads dates, timestamps, times and intervals in each epoch unit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TemporalInputs()
    {
        const string sql = "SELECT epoch(DATE '1970-01-01'), epoch(TIMESTAMP '1969-12-31 23:59:59.5'), "
            + "epoch(TIME '00:00:01.5'), epoch(INTERVAL '12 months'), "
            + "epoch_ms(INTERVAL '12 months'), epoch_us(INTERVAL '12 months'), epoch_ns(INTERVAL '12 months')";
        await GroupingAssertions.CheckAsync(sql, [[0D, -Half, OneAndHalf, YearSeconds, IntervalMilliseconds, IntervalMicroseconds, IntervalNanoseconds]]);
    }

    /// <summary>Distinguishes seconds, rounded timestamp milliseconds and exact smaller units.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FractionalEpochUnits()
    {
        const string sql = "SELECT epoch_ms(TIMESTAMP '1970-01-01 00:00:00.0016'), "
            + "epoch_ms(TIMESTAMP '1969-12-31 23:59:59.9984'), "
            + "epoch_ms(TIMESTAMP '1970-01-01 00:00:00.0005'), "
            + "epoch_ms(TIMESTAMP '1969-12-31 23:59:59.9995'), "
            + "epoch_us(TIMESTAMP '1969-12-31 23:59:59.999999'), "
            + "epoch_ns(TIMESTAMP '1969-12-31 23:59:59.999999'), "
            + "epoch_ms(TIME '00:00:00.0019'), epoch_us(TIME '00:00:00.0019'), epoch_ns(TIME '00:00:00.0019')";
        const long two = 2;
        const long thousand = 1000;
        const long nineteenHundred = 1900;
        const long oneMillionNineHundred = 1_900_000;
        await GroupingAssertions.CheckAsync(sql, [[two, -two, 1L, -1L, -1L, -thousand, 1L, nineteenHundred, oneMillionNineHundred]]);
    }

    /// <summary>Truncates an interval's elapsed component before adding calendar components.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedSignIntervalMilliseconds()
    {
        const string sql = "SELECT epoch_ms(INTERVAL '1 day -1 microsecond'), epoch_ms(INTERVAL '-1 day 1 microsecond')";
        const long millisecondsPerDay = 86_400_000;
        await GroupingAssertions.CheckAsync(sql, [[millisecondsPerDay, -millisecondsPerDay]]);
    }

    /// <summary>Converts integer milliseconds and fractional seconds back to timestamps.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InverseConversions()
    {
        const string sql = "SELECT epoch_ms(1001)::VARCHAR, epoch_ms(-1)::VARCHAR, epoch_ms(1::HUGEINT)::VARCHAR, "
            + "to_timestamp(1.5)::VARCHAR, to_timestamp(-0.5)::VARCHAR, to_timestamp(0)::VARCHAR";
        await GroupingAssertions.CheckAsync(
            sql,
            [["1970-01-01 00:00:01.001", "1969-12-31 23:59:59.999", "1970-01-01 00:00:00.001", "1970-01-01 00:00:01.5", "1969-12-31 23:59:59.5", "1970-01-01 00:00:00"]]);
    }

    /// <summary>Round trips integer counts through the existing timestamp constructors.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConstructorRoundTrips()
    {
        const string sql = "SELECT epoch_ms(make_timestamp_ms(1234)), epoch_us(make_timestamp(1234567)), epoch_ns(make_timestamp_ns(1234567000))";
        const long milliseconds = 1234;
        const long microseconds = 1_234_567;
        const long nanoseconds = 1_234_567_000;
        await GroupingAssertions.CheckAsync(sql, [[milliseconds, microseconds, nanoseconds]]);
    }

    /// <summary>Rounds fractional microsecond ties to the nearest even value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TimestampTies()
    {
        const string sql = "SELECT epoch_us(to_timestamp(0.0000005)), epoch_us(to_timestamp(0.0000015)), "
            + "epoch_us(to_timestamp(-0.0000005)), epoch_us(to_timestamp(-0.0000015))";
        const long two = 2;
        await GroupingAssertions.CheckAsync(sql, [[0L, two, 0L, -two]]);
    }

    /// <summary>Accepts integer input widths for both inverse conversions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerWidths()
    {
        object[] numbers = [(byte)1, (sbyte)1, (short)1, (ushort)1, 1, 1U, 1L, 1UL, (Int128)1];
        foreach (var number in numbers)
        {
            var milliseconds = SqlEpoch.Bind<object>("EPOCH_MS", [_ => number]);
            var seconds = SqlEpoch.Bind<object>("TO_TIMESTAMP", [_ => number]);
            var row = new object();
            await Assert.That(((DateTime)milliseconds(row)!).Ticks).IsEqualTo(DateTime.UnixEpoch.AddMilliseconds(1).Ticks);
            await Assert.That(((DateTime)seconds(row)!).Ticks).IsEqualTo(DateTime.UnixEpoch.AddSeconds(1).Ticks);
        }
    }

    /// <summary>Accepts fractional numeric widths when constructing timestamps.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FractionalWidths()
    {
        const float single = 1.5F;
        const double number = 1.5D;
        const decimal precise = 1.5M;
        const int milliseconds = 1500;
        object[] numbers = [single, number, precise];
        foreach (var value in numbers)
        {
            var seconds = SqlEpoch.Bind<object>("TO_TIMESTAMP", [_ => value]);
            await Assert.That(((DateTime)seconds(new())!).Ticks).IsEqualTo(DateTime.UnixEpoch.AddMilliseconds(milliseconds).Ticks);
        }
    }

    /// <summary>Preserves SQL null propagation for all epoch conversions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Nulls()
    {
        const string sql = "SELECT epoch(NULL), epoch_ms(NULL), epoch_us(NULL), epoch_ns(NULL), to_timestamp(NULL)";
        await GroupingAssertions.CheckAsync(sql, [[null, null, null, null, null]]);
    }

    /// <summary>Rejects invalid types and function arities.</summary>
    /// <param name="expression">Invalid invocation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("epoch(1)")]
    [Arguments("epoch_ms('invalid')")]
    [Arguments("epoch_us(1)")]
    [Arguments("epoch_ns(1)")]
    [Arguments("to_timestamp('1')")]
    [Arguments("to_timestamp(TRUE)")]
    [Arguments("epoch()")]
    [Arguments("epoch_ms(1,2)")]
    [Arguments("to_timestamp(1,2)")]
    [Arguments("to_timestamp(CAST('NaN' AS DOUBLE))")]
    [Arguments("to_timestamp(1e300)")]
    [Arguments("epoch_ms(9223372036854775807)")]
    [Arguments("epoch_ms(9223372036854775808::HUGEINT)")]
    [Arguments("epoch_ms(253402300800000)")]
    public async Task InvalidArguments(string expression)
    {
        var sql = $"SELECT {expression} AS value";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects integer epoch counts beyond their representable range.</summary>
    /// <param name="expression">Overflowing conversion.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("epoch_ns(DATE '9999-12-31')")]
    [Arguments("epoch_us(INTERVAL '2147483647 months')")]
    [Arguments("epoch_ns(INTERVAL '2147483647 days')")]
    public async Task Overflow(string expression)
    {
        var sql = $"SELECT {expression} AS value";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<OverflowException>();
    }
}
