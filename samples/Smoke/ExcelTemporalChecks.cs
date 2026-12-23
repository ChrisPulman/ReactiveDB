// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

#if FULL_RELEASE
using ReactiveDB;

namespace Smoke;

/// <summary>Checks opt-in typed Excel temporal round trips in Native AOT.</summary>
internal static class ExcelTemporalChecks
{
    /// <summary>Worksheet carrying typed temporal cells.</summary>
    private const string SheetName = "Temporal";

    /// <summary>Leap year used by calendar values.</summary>
    private const int Year = 2024;

    /// <summary>Leap-day number.</summary>
    private const int Day = 29;

    /// <summary>February month number.</summary>
    private const int Month = 2;

    /// <summary>Clock hour.</summary>
    private const int Hour = 12;

    /// <summary>Clock minute.</summary>
    private const int Minute = 34;

    /// <summary>Clock second.</summary>
    private const int Second = 56;

    /// <summary>Fractional milliseconds retained by typed reads.</summary>
    private const int Millisecond = 123;

    /// <summary>Elapsed days distinguish duration from time of day.</summary>
    private const int ElapsedDays = 2;

    /// <summary>Writes date, time, timestamp and elapsed duration cells with typed styles.</summary>
    /// <returns>Whether typed readers recover exact carriers while legacy readers remain numeric.</returns>
    internal static async Task<bool> VerifyAsync()
    {
        var day = new DateOnly(Year, Month, Day);
        var clock = new TimeOnly(Hour, Minute, Second, Millisecond);
        var timestamp = new DateTime(Year, Month, Day, Hour, Minute, Second, Millisecond, DateTimeKind.Unspecified);
        var elapsed = new TimeSpan(ElapsedDays, Hour, Minute, Second, Millisecond);
        object?[][] input = [[day, clock, timestamp, elapsed, null, "literal"]];
        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteTypedAsync(stream, input.ToAsyncEnumerable(), SheetName, CancellationToken.None).ConfigureAwait(false);
        stream.Position = 0;
        var rows = await ExcelWorkbook.ReadTypedAsync(stream, SheetName, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != 1 || rows[0].Length != input[0].Length)
        {
            return false;
        }

        if (!rows[0].AsSpan().SequenceEqual(input[0]))
        {
            return false;
        }

        stream.Position = 0;
        var range = await ExcelWorkbook.ReadRangeTypedAsync(stream, "B1:D1", SheetName, CancellationToken.None)
            .ToArrayAsync().ConfigureAwait(false);
        if (range is not [[TimeOnly actualClock, DateTime actualStamp, TimeSpan actualElapsed]]
            || actualClock != clock || actualStamp.Kind != DateTimeKind.Unspecified || actualStamp != timestamp || actualElapsed != elapsed)
        {
            return false;
        }

        stream.Position = 0;
        var legacy = await ExcelWorkbook.ReadAsync(stream, SheetName, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        return legacy is [[decimal, decimal, decimal, decimal, null, "literal"]] && stream.CanRead;
    }
}
#endif
