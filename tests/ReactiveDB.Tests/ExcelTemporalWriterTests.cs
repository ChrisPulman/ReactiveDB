// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks typed worksheet writing overloads and temporal boundary values.</summary>
public sealed class ExcelTemporalWriterTests
{
    /// <summary>Explicit worksheet name.</summary>
    private const string Sheet = "Temporal";

    /// <summary>Round trips typed values through each single-sheet write overload.</summary>
    /// <param name="overload">Selected public overload.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task EveryWriteOverloadRoundTripsTemporalValues(int overload)
    {
        var firstDate = DateOnly.Parse("1900-01-01", CultureInfo.InvariantCulture);
        var leapBoundary = DateOnly.Parse("1900-03-01", CultureInfo.InvariantCulture);
        var timestamp = DateTime.Parse("2024-02-29 23:59:59.123", CultureInfo.InvariantCulture);
        var time = TimeOnly.Parse("23:59:59.999", CultureInfo.InvariantCulture);
        var duration = TimeSpan.Parse("3.12:34:56.789", CultureInfo.InvariantCulture);
        object?[][] input = [[firstDate, leapBoundary, DateOnly.MaxValue, TimeOnly.MinValue, time, timestamp, TimeSpan.Zero, duration, null]];
        await using var stream = new MemoryStream();
        const int named = 2;
        const int namedToken = 3;
        switch (overload)
        {
            case 0:
            {
                await ExcelWorkbook.WriteTypedAsync(stream, input.ToAsyncEnumerable());
                break;
            }

            case 1:
            {
                await ExcelWorkbook.WriteTypedAsync(stream, input.ToAsyncEnumerable(), CancellationToken.None);
                break;
            }

            case named:
            {
                await ExcelWorkbook.WriteTypedAsync(stream, input.ToAsyncEnumerable(), Sheet);
                break;
            }

            case namedToken:
            {
                await ExcelWorkbook.WriteTypedAsync(stream, input.ToAsyncEnumerable(), Sheet, CancellationToken.None);
                break;
            }
        }

        await Assert.That(stream.CanWrite).IsTrue();
        stream.Position = 0;
        var actual = await ExcelWorkbook.ReadTypedAsync(stream, overload >= named ? Sheet : null, CancellationToken.None).SingleAsync();
        await Assert.That(actual.Length).IsEqualTo(input[0].Length);
        for (var index = 0; index < actual.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(input[0][index]);
        }
    }
}
