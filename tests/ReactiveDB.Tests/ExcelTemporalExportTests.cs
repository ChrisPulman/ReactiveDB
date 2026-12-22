// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises temporal values through Excel workbook export and import.</summary>
public sealed class ExcelTemporalExportTests
{
    /// <summary>Writes temporal values as invariant round-trip strings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task WriteAsync_TemporalValues_ReadsInvariantRoundTripStrings()
    {
        const int columnCount = 5;
        const int year = 2024;
        const int month = 2;
        const int day = 29;
        const int hour = 13;
        const int minute = 14;
        const int second = 15;
        const int fractionalTicks = 1_234_567;
        const double offsetHours = 5.5;
        object?[][] rows =
        [
            [
                new DateOnly(year, month, day),
                new TimeOnly(hour, minute, second).Add(TimeSpan.FromTicks(fractionalTicks)),
                new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc).AddTicks(fractionalTicks),
                new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified).AddTicks(fractionalTicks),
                new DateTimeOffset(year, month, day, hour, minute, second, TimeSpan.FromHours(offsetHours)).AddTicks(fractionalTicks),
            ],
        ];

        await using var stream = new MemoryStream();
        await ExcelWorkbook.WriteAsync(stream, rows.ToAsyncEnumerable());
        stream.Position = 0;

        var result = await ExcelWorkbook.ReadAsync(stream).SingleAsync();
        await Assert.That(result.Length).IsEqualTo(columnCount);
        await Assert.That(result[0]).IsEqualTo("2024-02-29");
        await Assert.That(result[1]).IsEqualTo("13:14:15.1234567");
        await Assert.That(result[2]).IsEqualTo("2024-02-29T13:14:15.1234567Z");
        await Assert.That(result[3]).IsEqualTo("2024-02-29T13:14:15.1234567");
        await Assert.That(result[4]).IsEqualTo("2024-02-29T13:14:15.1234567+05:30");
    }
}
