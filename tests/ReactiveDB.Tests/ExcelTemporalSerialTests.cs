// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed Excel serial boundaries and millisecond rounding.</summary>
public sealed class ExcelTemporalSerialTests
{
    /// <summary>Built-in date format identifier.</summary>
    private const int DateFormat = 14;

    /// <summary>Built-in time format identifier.</summary>
    private const int TimeFormat = 21;

    /// <summary>Built-in date-time format identifier.</summary>
    private const int TimestampFormat = 22;

    /// <summary>Built-in elapsed time format identifier.</summary>
    private const int DurationFormat = 46;

    /// <summary>Rejects impossible serials and values beyond their CLR representation.</summary>
    /// <param name="format">Built-in number format identifier.</param>
    /// <param name="serial">Serialized numeric cell value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(DateFormat, "-1")]
    [Arguments(DateFormat, "60")]
    [Arguments(DateFormat, "60.5")]
    [Arguments(DateFormat, "2958466")]
    [Arguments(TimestampFormat, "-0.5")]
    [Arguments(TimestampFormat, "60")]
    [Arguments(TimestampFormat, "60.75")]
    [Arguments(TimestampFormat, "2958466")]
    [Arguments(TimestampFormat, "2958465.999999999")]
    [Arguments(TimeFormat, "-0.01")]
    [Arguments(TimeFormat, "1")]
    [Arguments(TimeFormat, "1.5")]
    [Arguments(TimeFormat, "0.999999999")]
    [Arguments(DurationFormat, "-1")]
    [Arguments(DurationFormat, "10675199.116730066")]
    [Arguments(DurationFormat, "1E80")]
    [Arguments(DurationFormat, "10675200")]
    public async Task RejectsImpossibleSerials(int format, string serial)
    {
        await using var stream = Open(format, serial);
        await Assert.That(async () => await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Date-only fractional values retain their date before and after the fictitious leap day.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DateSerialsAroundFictitiousDay()
    {
        const int year = 1900;
        const int february = 2;
        const int march = 3;
        const int lastFebruaryDay = 28;
        await Assert.That(await ReadAsync(DateFormat, "59.999999999")).IsEqualTo(new DateOnly(year, february, lastFebruaryDay));
        await Assert.That(await ReadAsync(DateFormat, "61.25")).IsEqualTo(new DateOnly(year, march, 1));
    }

    /// <summary>The 1904 system has no fictitious leap day at serial 60.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DaySixtyIn1904System()
    {
        const int year = 1904;
        const int march = 3;
        await Assert.That(await ReadAsync(DateFormat, "60.75", "1")).IsEqualTo(new DateOnly(year, march, 1));
    }

    /// <summary>Timestamp rounding may cross a real day boundary after the phantom day is skipped.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TimestampRoundingAcrossMidnight()
    {
        const int year = 1900;
        const int march = 3;
        const int secondDay = 2;
        await Assert.That(await ReadAsync(TimestampFormat, "59.999999999"))
            .IsEqualTo(new DateTime(year, march, 1, 0, 0, 0, DateTimeKind.Unspecified));
        await Assert.That(await ReadAsync(TimestampFormat, "61.999999999"))
            .IsEqualTo(new DateTime(year, march, secondDay, 0, 0, 0, DateTimeKind.Unspecified));
    }

    /// <summary>Rounds a near-midnight clock and an elapsed duration to the nearest millisecond.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TimeAndDurationRoundToMilliseconds()
    {
        const int hour = 23;
        const int minute = 59;
        const int second = 59;
        const int millisecond = 999;
        const int twoDays = 2;
        await Assert.That(await ReadAsync(TimeFormat, "0.99999999")).IsEqualTo(new TimeOnly(hour, minute, second, millisecond));
        await Assert.That(await ReadAsync(DurationFormat, "1.999999999")).IsEqualTo(TimeSpan.FromDays(twoDays));
    }

    /// <summary>Reads a single typed cell from an independently authored worksheet.</summary>
    /// <param name="format">Cell number format.</param>
    /// <param name="serial">Serialized numeric value.</param>
    /// <param name="date1904">Optional workbook date-system attribute.</param>
    /// <returns>The decoded cell value.</returns>
    private static async Task<object?> ReadAsync(int format, string serial, string? date1904 = null)
    {
        await using var stream = Open(format, serial, date1904);
        var row = await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(stream.CanRead).IsTrue();
        return row[0];
    }

    /// <summary>Creates a worksheet with a styled numeric cell.</summary>
    /// <param name="format">Cell number format.</param>
    /// <param name="serial">Serialized numeric value.</param>
    /// <param name="date1904">Optional workbook date-system attribute.</param>
    /// <returns>Readable workbook.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Open(int format, string serial, string? date1904 = null) =>
        ExcelTemporalFixture.Open($"<c r='A1' s='1'><v>{serial}</v></c>", ExcelTemporalFixture.Styles(0, format), date1904);
}
