// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks typed Excel reads for built-in number formats.</summary>
public sealed class ExcelTemporalBuiltInTests
{
    /// <summary>Date result selector.</summary>
    private const string Date = "date";

    /// <summary>Clock result selector.</summary>
    private const string Clock = "clock";

    /// <summary>Timestamp result selector.</summary>
    private const string Timestamp = "timestamp";

    /// <summary>Duration result selector.</summary>
    private const string Duration = "duration";

    /// <summary>Numbers use their cell XF's built-in format and retain unrecognized formats as decimal.</summary>
    /// <param name="format">Excel number format ID.</param>
    /// <param name="serial">Numeric cell content.</param>
    /// <param name="kind">Expected result kind.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(14, "61.75", Date)]
    [Arguments(15, "61.75", Date)]
    [Arguments(16, "61.75", Date)]
    [Arguments(17, "61.75", Date)]
    [Arguments(18, "0.5", Clock)]
    [Arguments(19, "0.5", Clock)]
    [Arguments(20, "0.5", Clock)]
    [Arguments(21, "0.5", Clock)]
    [Arguments(22, "61.5", Timestamp)]
    [Arguments(45, "0.5", Clock)]
    [Arguments(46, "1.5", Duration)]
    [Arguments(47, "0.5", Clock)]
    [Arguments(0, "61.5", "number")]
    [Arguments(1, "61.5", "number")]
    [Arguments(2, "61.5", "number")]
    [Arguments(49, "61.5", "number")]
    public async Task BuiltInFormatsChooseLogicalType(int format, string serial, string kind)
    {
        var styles = ExcelTemporalFixture.Styles(format);
        await using var source = ExcelTemporalFixture.Open($"<c r='A1' s='0'><v>{serial}</v></c>", styles);
        var row = await ExcelWorkbook.ReadTypedAsync(source, CancellationToken.None).SingleAsync();
        await Assert.That(row.Length).IsEqualTo(1);
        const int year = 1900;
        const int march = 3;
        const int noon = 12;
        const int durationHours = 36;
        const decimal number = 61.5M;
        object expected = kind switch
        {
            Date => new DateOnly(year, march, 1),
            Clock => new TimeOnly(noon, 0),
            Timestamp => new DateTime(year, march, 1, noon, 0, 0, DateTimeKind.Unspecified),
            Duration => TimeSpan.FromHours(durationHours),
            _ => number,
        };
        await Assert.That(row[0]).IsEqualTo(expected);
        if (row[0] is DateTime timestamp)
        {
            await Assert.That(timestamp.Kind).IsEqualTo(DateTimeKind.Unspecified);
        }

        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Without a styles part the default format remains an ordinary decimal number.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MissingStylesUsesNumericDefault()
    {
        const decimal expected = 61.5M;
        await using var source = ExcelTemporalFixture.Open("<c r='A1'><v>61.5</v></c>");
        var row = await ExcelWorkbook.ReadTypedAsync(source, CancellationToken.None).SingleAsync();
        await Assert.That(row[0]).IsEqualTo(expected);
    }
}
