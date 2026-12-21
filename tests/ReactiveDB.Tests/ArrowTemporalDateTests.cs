// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Independent Arrow date value fixtures.</summary>
public sealed class ArrowTemporalDateTests
{
    /// <summary>Arrow Date type discriminator.</summary>
    private const byte DateType = 8;

    /// <summary>Number of milliseconds in a day.</summary>
    private const long MillisecondsPerDay = 86_400_000;

    /// <summary>Date32 values are signed days from the Unix epoch.</summary>
    /// <param name="days">Fixture days.</param>
    /// <param name="year">Fixture year.</param>
    /// <param name="month">Fixture month.</param>
    /// <param name="day">Fixture day.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(-719_162, 1, 1, 1)]
    [Arguments(-1, 1969, 12, 31)]
    [Arguments(0, 1970, 1, 1)]
    [Arguments(1, 1970, 1, 2)]
    [Arguments(2_932_896, 9999, 12, 31)]
    public async Task ReadsDate32Async(int days, int year, int month, int day)
    {
        var data = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(data, days);
        var value = await ArrowTemporalFixture.ReadAsync(DateType, 0, null, null, data);
        await Assert.That(value).IsEqualTo(new DateOnly(year, month, day));
    }

    /// <summary>Date64 values are whole-day milliseconds from the Unix epoch.</summary>
    /// <param name="days">Fixture days.</param>
    /// <param name="year">Fixture year.</param>
    /// <param name="month">Fixture month.</param>
    /// <param name="day">Fixture day.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(-719_162, 1, 1, 1)]
    [Arguments(-1, 1969, 12, 31)]
    [Arguments(0, 1970, 1, 1)]
    [Arguments(1, 1970, 1, 2)]
    [Arguments(2_932_896, 9999, 12, 31)]
    public async Task ReadsDate64Async(int days, int year, int month, int day)
    {
        var data = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(data, days * MillisecondsPerDay);
        var value = await ArrowTemporalFixture.ReadAsync(DateType, 1, null, null, data);
        await Assert.That(value).IsEqualTo(new DateOnly(year, month, day));
    }

    /// <summary>The Arrow date unit defaults to milliseconds when omitted.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsDefaultDateUnitAsync()
    {
        var data = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(data, -MillisecondsPerDay);
        var value = await ArrowTemporalFixture.ReadAsync(DateType, null, null, null, data);
        await Assert.That(value).IsEqualTo(DateOnly.FromDateTime(DateTime.UnixEpoch).AddDays(-1));
    }

    /// <summary>Date32 values outside the DateOnly range are rejected.</summary>
    /// <param name="days">Fixture days.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(-719_163)]
    [Arguments(2_932_897)]
    [Arguments(int.MinValue)]
    [Arguments(int.MaxValue)]
    public async Task RejectsOutOfRangeDate32Async(int days)
    {
        var data = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(data, days);
        _ = await Assert.That(() => ArrowTemporalFixture.ReadAsync(DateType, 0, null, null, data)).Throws<FormatException>();
    }

    /// <summary>Date64 values must represent a whole day inside the DateOnly range.</summary>
    /// <param name="milliseconds">Fixture milliseconds.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(-62_135_683_200_000L)]
    [Arguments(253_402_300_800_000L)]
    [Arguments(-1L)]
    [Arguments(1L)]
    [Arguments(long.MinValue)]
    [Arguments(long.MaxValue)]
    public async Task RejectsInvalidDate64Async(long milliseconds)
    {
        var data = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(data, milliseconds);
        _ = await Assert.That(() => ArrowTemporalFixture.ReadAsync(DateType, 1, null, null, data)).Throws<FormatException>();
    }
}
