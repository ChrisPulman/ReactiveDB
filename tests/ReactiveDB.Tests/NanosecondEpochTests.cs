// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact nanosecond constructor and epoch conversions.</summary>
public sealed class NanosecondEpochTests
{
    /// <summary>Largest positive sub-tick remainder.</summary>
    private const long SubTick = 99;

    /// <summary>Nanoseconds in one CLR tick.</summary>
    private const long Tick = 100;

    /// <summary>Two epoch units.</summary>
    private const long Two = 2;

    /// <summary>Preserves every signed nanosecond through SQL evaluation.</summary>
    /// <param name="count">Signed nanoseconds.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1L)]
    [Arguments(-1L)]
    [Arguments(SubTick)]
    [Arguments(-SubTick)]
    [Arguments(Tick)]
    [Arguments(-Tick)]
    [Arguments(long.MinValue + 1)]
    [Arguments(long.MaxValue - 1)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RoundTrip(long count) => GroupingAssertions.CheckAsync(
        $"SELECT epoch_ns(make_timestamp_ns({count.ToString(System.Globalization.CultureInfo.InvariantCulture)}))",
        [[count]]);

    /// <summary>Applies timestamp rounding and floor rules while retaining fractional seconds.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CoarseUnits()
    {
        const string sql = "SELECT epoch_ms(make_timestamp_ns(1999999)), epoch_ms(make_timestamp_ns(-1999999)), "
            + "epoch_us(make_timestamp_ns(1999)), epoch_us(make_timestamp_ns(-1999)), "
            + "epoch(make_timestamp_ns(1)), epoch(make_timestamp_ns(-1)), make_timestamp_ns(NULL), "
            + "epoch_ms(make_timestamp_ns(1)), epoch_ms(make_timestamp_ns(-1)), epoch_us(make_timestamp_ns(-100))";
        const double nanosecond = 0.000000001;
        await GroupingAssertions.CheckAsync(sql, [[Two, -Two, 1L, -Two, nanosecond, -nanosecond, null, 0L, 0L, -1L]]);
    }

    /// <summary>Retains nanosecond precision even when the input is exactly tick aligned.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Projection() => GroupingAssertions.CheckAsync(
        "SELECT make_timestamp_ns(100), make_timestamp_ns(1)",
        [[new SqlExtendedTemporal(Tick, SqlTemporalUnit.Nanosecond), new SqlExtendedTemporal(1, SqlTemporalUnit.Nanosecond)]]);

    /// <summary>Rejects constructor narrowing and epoch extraction overflow.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Overflow()
    {
        await Assert.That(static () => SqlTemporalConstructor.Bind<object>("MAKE_TIMESTAMP_NS", [static _ => (Int128)long.MaxValue + 1])(new())).Throws<FormatException>();
        await Assert.That(static () => SqlEpoch.Bind<object>("EPOCH_NS", [static _ => new NanosecondTimestamp((Int128)long.MaxValue + 1, false)])(new())).Throws<OverflowException>();
    }
}
