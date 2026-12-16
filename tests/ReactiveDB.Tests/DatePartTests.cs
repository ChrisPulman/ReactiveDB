// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using TUnit.Assertions;
using TUnit.Core;

namespace ReactiveDB.Tests;

/// <summary>Calendar function behavior.</summary>
public class DatePartTests
{
    /// <summary>Reusable input.</summary>
    private static readonly int[] Input = [0];

    /// <summary>Checks all calendar units and aliases.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task CalendarUnits()
    {
        const int fractionalTicks = 123;
        const int dayIndex = 3;
        var date = new DateTime(2024, 8, 19, 14, 35, 47, DateTimeKind.Utc).AddTicks(fractionalTicks);
        var units = new[] { "year", "quarter", "month", "day", "hour", "minute", "second" };
        var expected = new[] { 2024, 3, 8, 19, 14, 35, 47 };
        var starts = new[]
        {
            date.AddMonths(1 - date.Month).AddDays(1 - date.Day).AddTicks(-(date.Ticks % TimeSpan.TicksPerDay)),
            date.AddMonths(-1).AddDays(1 - date.Day).AddTicks(-(date.Ticks % TimeSpan.TicksPerDay)),
            date.AddDays(1 - date.Day).AddTicks(-(date.Ticks % TimeSpan.TicksPerDay)),
            DateOnly.FromDateTime(date).ToDateTime(TimeOnly.MinValue),
            date.AddTicks(-(date.Ticks % TimeSpan.TicksPerHour)),
            date.AddTicks(-(date.Ticks % TimeSpan.TicksPerMinute)),
            date.AddTicks(-fractionalTicks),
        };
        var aliases = new[] { ("date_part", "date_trunc"), ("datepart", "datetrunc") };
        foreach (var value in new object[] { date, DateOnly.FromDateTime(date) })
        {
            var columns = new Dictionary<string, Func<int, object?>> { ["v"] = _ => value };
            for (var i = 0; i < units.Length; i++)
            {
                foreach (var alias in aliases)
                {
                    var row = await Input.ToAsyncEnumerable().QuerySql($"SELECT {alias.Item1}('{units[i]}s',v) AS p, {alias.Item2}('{units[i]}',v) AS t FROM inputs", columns).SingleAsync();
                    await Assert.That(row["p"]).IsEqualTo(value is DateOnly && i > dayIndex ? 0 : expected[i]);
                    await Assert.That(row["t"]).IsEqualTo(value is DateOnly ? (object)DateOnly.FromDateTime(starts[i]) : DateTime.SpecifyKind(starts[i], DateTimeKind.Utc));
                }
            }
        }
    }

    /// <summary>Checks null propagation and invalid operands.</summary>
    /// <returns>Verification task.</returns>
    [Test]
    public async Task InvalidAndNull()
    {
        var columns = new Dictionary<string, Func<int, object?>>();
        var nullArgs = new[] { "NULL, 1", "'year', NULL" };
        var invalidArgs = new[] { "'year'", "'year',1", "'unknown',DATE '2024-01-01'", "'yearss',DATE '2024-01-01'" };
        foreach (var name in new[] { "date_part", "date_trunc", "datepart", "datetrunc" })
        {
            foreach (var args in nullArgs)
            {
                var row = await Input.ToAsyncEnumerable().QuerySql($"SELECT {name}({args}) AS v", columns).SingleAsync();
                await Assert.That(row["v"]).IsNull();
            }

            foreach (var args in invalidArgs)
            {
                await Assert.That(async () => await Input.ToAsyncEnumerable().QuerySql($"SELECT {name}({args})", columns).ToArrayAsync()).Throws<FormatException>();
            }
        }
    }
}
