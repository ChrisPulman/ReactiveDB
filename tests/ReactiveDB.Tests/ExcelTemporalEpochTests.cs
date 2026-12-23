// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks workbook date-system selection and Excel serial boundaries.</summary>
public sealed class ExcelTemporalEpochTests
{
    /// <summary>Built-in date number format.</summary>
    private const int DateFormat = 14;

    /// <summary>Both date systems map boundary serials to their calendar dates.</summary>
    /// <param name="date1904">Optional workbook date-system attribute.</param>
    /// <param name="serial">Raw numeric cell value.</param>
    /// <param name="year">Expected year.</param>
    /// <param name="month">Expected month.</param>
    /// <param name="day">Expected day.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null, "1", 1900, 1, 1)]
    [Arguments(null, "59", 1900, 2, 28)]
    [Arguments("0", "61", 1900, 3, 1)]
    [Arguments("false", "1", 1900, 1, 1)]
    [Arguments("false", "59.75", 1900, 2, 28)]
    [Arguments("true", "0", 1904, 1, 1)]
    [Arguments("true", "1", 1904, 1, 2)]
    [Arguments("1", "59", 1904, 2, 29)]
    [Arguments("1", "60", 1904, 3, 1)]
    [Arguments("1", "60.75", 1904, 3, 1)]
    public async Task ReadsDates(string? date1904, string serial, int year, int month, int day)
    {
        var cells = $"<c r='A1' s='0'><v>{serial}</v></c>";
        await using var stream = ExcelTemporalFixture.Open(cells, ExcelTemporalFixture.Styles(DateFormat), date1904);
        var row = await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(row.Length).IsEqualTo(1);
        await Assert.That(row[0]).IsEqualTo(new DateOnly(year, month, day));
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>The fictitious 1900 leap day, negative and out-of-range serials are rejected.</summary>
    /// <param name="serial">Invalid date serial.</param>
    /// <param name="date1904">Optional workbook date-system attribute.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("60", null)]
    [Arguments("60.5", "false")]
    [Arguments("60", "0")]
    [Arguments("-1", null)]
    [Arguments("-1", "1")]
    [Arguments("2958466", "false")]
    [Arguments("9999999999999999999999999999", "true")]
    public async Task RejectsImpossibleDates(string serial, string? date1904)
    {
        var cells = $"<c r='A1' s='0'><v>{serial}</v></c>";
        await using var stream = ExcelTemporalFixture.Open(cells, ExcelTemporalFixture.Styles(DateFormat), date1904);
        await Assert.That(async () => await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Only the four XML boolean spellings are accepted for the workbook date system.</summary>
    /// <param name="date1904">Malformed date-system attribute.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("yes")]
    [Arguments("2")]
    [Arguments("-1")]
    [Arguments("TRUE")]
    [Arguments("False")]
    public async Task RejectsInvalidDateSystem(string date1904)
    {
        const string cells = "<c r='A1' s='0'><v>1</v></c>";
        await using var stream = ExcelTemporalFixture.Open(cells, ExcelTemporalFixture.Styles(DateFormat), date1904);
        await Assert.That(async () => await ExcelWorkbook.ReadTypedAsync(stream, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(stream.CanRead).IsTrue();
    }
}
