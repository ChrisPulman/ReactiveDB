// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed temporal projection through every range-reading overload.</summary>
public sealed class ExcelTemporalRangeTests
{
    /// <summary>Built-in date number format.</summary>
    private const int DateFormat = 14;

    /// <summary>Built-in time number format.</summary>
    private const int TimeFormat = 21;

    /// <summary>Built-in timestamp number format.</summary>
    private const int TimestampFormat = 22;

    /// <summary>Built-in elapsed duration number format.</summary>
    private const int DurationFormat = 46;

    /// <summary>Year of the date fixture.</summary>
    private const int Year = 1900;

    /// <summary>Month of the date fixture.</summary>
    private const int March = 3;

    /// <summary>Column index of the elapsed duration.</summary>
    private const int DurationIndex = 3;

    /// <summary>Noon hour in the time fixture.</summary>
    private const int Noon = 12;

    /// <summary>Duration in hours.</summary>
    private const int ElapsedHours = 36;

    /// <summary>Number of selected columns.</summary>
    private const int Width = 4;

    /// <summary>Temporal rectangle between invalid cells.</summary>
    private const string Range = "B1:E1";

    /// <summary>Valid temporal cells with invalid cached values on both sides.</summary>
    private const string Cells = "<c r='A1' s='1'><v>60</v></c>"
        + "<c r='B1' s='1'><v>61</v></c><c r='C1' s='2'><v>0.5</v></c>"
        + "<c r='D1' s='3'><v>61.5</v></c><c r='E1' s='4'><v>1.5</v></c>"
        + "<c r='F1' t='b'><v>2</v></c>";

    /// <summary>Reads the same typed values using each public overload while skipping invalid cells.</summary>
    /// <param name="overload">Overload selection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task ProjectsTemporalCells(int overload)
    {
        await using var stream = Open();
        const int named = 2;
        var sequence = overload switch
        {
            0 => ExcelWorkbook.ReadRangeTypedAsync(stream, Range),
            1 => ExcelWorkbook.ReadRangeTypedAsync(stream, Range, CancellationToken.None),
            named => ExcelWorkbook.ReadRangeTypedAsync(stream, Range, "Sheet1"),
            _ => ExcelWorkbook.ReadRangeTypedAsync(stream, Range, "Sheet1", CancellationToken.None),
        };
        var rows = await sequence.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Length).IsEqualTo(Width);
        await Assert.That(rows[0][0]).IsEqualTo(new DateOnly(Year, March, 1));
        await Assert.That(rows[0][1]).IsEqualTo(new TimeOnly(Noon, 0));
        await Assert.That(rows[0][2]).IsEqualTo(new DateTime(Year, March, 1, Noon, 0, 0, DateTimeKind.Unspecified));
        await Assert.That(rows[0][DurationIndex]).IsEqualTo(TimeSpan.FromHours(ElapsedHours));
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects invalid temporal and non-temporal values when they are selected.</summary>
    /// <param name="range">Single-cell selection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("A1")]
    [Arguments("F1")]
    public async Task SelectedInvalidCellFails(string range)
    {
        await using var stream = Open();
        await Assert.That(async () => await ExcelWorkbook.ReadRangeTypedAsync(stream, range).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Legacy range reading retains numeric cell values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LegacyRangeKeepsSerialNumbers()
    {
        const decimal dateSerial = 61M;
        const decimal timeSerial = 0.5M;
        await using var stream = Open();
        var row = await ExcelWorkbook.ReadRangeAsync(stream, Range).SingleAsync();
        await Assert.That(row[0]).IsEqualTo(dateSerial);
        await Assert.That(row[1]).IsEqualTo(timeSerial);
    }

    /// <summary>Creates an independently authored workbook with temporal style indexes.</summary>
    /// <returns>Workbook stream positioned at the beginning.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Open() => ExcelTemporalFixture.Open(Cells, ExcelTemporalFixture.Styles(0, DateFormat, TimeFormat, TimestampFormat, DurationFormat));
}
