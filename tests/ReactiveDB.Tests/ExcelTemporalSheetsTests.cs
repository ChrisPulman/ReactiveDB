// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed temporal values across multiple worksheets while raw readers retain serial numbers.</summary>
public sealed class ExcelTemporalSheetsTests
{
    /// <summary>Calendar worksheet name.</summary>
    private const string Calendar = "Calendar";

    /// <summary>Clock worksheet name.</summary>
    private const string Clock = "Clock";

    /// <summary>Fixture year.</summary>
    private const int Year = 2024;

    /// <summary>Leap day month.</summary>
    private const int Month = 2;

    /// <summary>Leap day.</summary>
    private const int Day = 29;

    /// <summary>Fixture clock hour.</summary>
    private const int Hour = 12;

    /// <summary>Noon or twelve elapsed hours as a workbook serial.</summary>
    private const decimal HalfDay = 0.5M;

    /// <summary>Typed sheet writes support named and all-sheet readers with both token overload forms.</summary>
    /// <param name="explicitToken">Whether the overload supplies an explicit token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MultipleSheetsRoundTripTypedAndRaw(bool explicitToken)
    {
        var date = new DateOnly(Year, Month, Day);
        var stamp = new DateTime(Year, Month, Day, Hour, 0, 0, DateTimeKind.Unspecified);
        var time = new TimeOnly(Hour, 0);
        var duration = TimeSpan.FromHours(Hour);
        object?[][] calendarRows = [[date, stamp]];
        object?[][] clockRows = [[time, duration]];
        ExcelWorksheet[] sheets = [new(Calendar, calendarRows.ToAsyncEnumerable()), new(Clock, clockRows.ToAsyncEnumerable())];
        await using var stream = new MemoryStream();
        if (explicitToken)
        {
            await ExcelWorkbook.WriteSheetsTypedAsync(stream, sheets, CancellationToken.None);
        }
        else
        {
            await ExcelWorkbook.WriteSheetsTypedAsync(stream, sheets);
        }

        stream.Position = 0;
        var all = explicitToken ? ExcelWorkbook.ReadAllTypedAsync(stream, CancellationToken.None) : ExcelWorkbook.ReadAllTypedAsync(stream);
        var rows = await all.ToArrayAsync();
        const int count = 2;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[0].SheetName).IsEqualTo(Calendar);
        await Assert.That(rows[1].SheetName).IsEqualTo(Clock);
        await Assert.That(rows[0].Values[0]).IsEqualTo(date);
        await Assert.That(rows[0].Values[1]).IsEqualTo(stamp);
        await Assert.That(rows[1].Values[0]).IsEqualTo(time);
        await Assert.That(rows[1].Values[1]).IsEqualTo(duration);
        stream.Position = 0;
        var named = explicitToken ? ExcelWorkbook.ReadTypedAsync(stream, Clock, CancellationToken.None) : ExcelWorkbook.ReadTypedAsync(stream, Clock);
        var selected = await named.SingleAsync();
        await Assert.That(selected[0]).IsEqualTo(time);
        await Assert.That(selected[1]).IsEqualTo(duration);
        stream.Position = 0;
        var raw = await ExcelWorkbook.ReadAllAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(raw.Length).IsEqualTo(count);
        foreach (var row in raw)
        {
            foreach (var cell in row.Values)
            {
                await Assert.That(cell).IsTypeOf<decimal>();
            }
        }

        await Assert.That((decimal)raw[1].Values[0]!).IsEqualTo(HalfDay);
        await Assert.That((decimal)raw[1].Values[1]!).IsEqualTo(HalfDay);
        await Assert.That(stream.CanRead).IsTrue();
    }
}
