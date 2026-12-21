// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invalid and incomplete date fields and week arithmetic bounds.</summary>
public sealed class ExtendedWeekFieldTests
{
    /// <summary>Rejects incomplete and repeated fields even when no CLR date can bind.</summary>
    /// <param name="input">Invalid input.</param>
    /// <param name="layout">Layout to parse.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("12000-01-02 Monday", "%Y-%m-%d %A")]
    [Arguments("12000-01-02 Sun Sunday", "%Y-%m-%d %a %A")]
    [Arguments("12000-01-02 xxx", "%Y-%m-%d %a")]
    [Arguments("12000-24", "%Y-%y")]
    [Arguments("12000-24", "%G-%y")]
    [Arguments("12000-12000-01-2", "%G-%G-%V-%u")]
    [Arguments("12000-", "%Y-%G")]
    [Arguments("12000-54-2", "%G-%V-%u")]
    [Arguments("12000-12-31 x", "%Y-%m-%d %A")]
    public async Task InvalidFields(string input, string layout)
    {
        var value = SqlExtendedDateParse.Parse(input, layout, false);
        await Assert.That(value).IsNull();
    }

    /// <summary>Reads composite layouts and alternate month and clock names on extended dates.</summary>
    /// <param name="input">Calendar text.</param>
    /// <param name="layout">Layout to parse.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("12000-01-02 03:04:05", "%c")]
    [Arguments("12000-01-02 03:04:05 Sunday", "%c %A")]
    [Arguments("12000-01-02 03:04:05 Sun", "%c %a")]
    [Arguments("12000-01-02 03:04:05", "%x %X")]
    [Arguments("12000-Jan-02 03:04:05", "%Y-%h-%d %T")]
    [Arguments("12000-Jan-02 03:04:05%", "%Y-%b-%d %T%%")]
    [Arguments("12000-January-02 03:04:05.000", "%Y-%B-%d %T.%g")]
    public async Task CompositeFields(string input, string layout)
    {
        var value = SqlExtendedDateParse.Parse(input, layout, false);
        await Assert.That(value?.ToString()).IsEqualTo("12000-01-02 03:04:05");
    }

    /// <summary>Unknown calendar directives cannot consume text as a valid extended date.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnknownDirectives()
    {
        foreach (var code in "!?CEFJKLNOPQRZiloqrstvz")
        {
            await Assert.That(SqlExtendedDateParse.Parse("12000-123", $"%Y-%{code}", false)).IsNull();
        }
    }

    /// <summary>Rejects invalid normalized fields before forming a timestamp.</summary>
    /// <param name="year">Year to resolve.</param>
    /// <param name="unit">Week numbering convention.</param>
    /// <param name="week">Week number.</param>
    /// <param name="day">Normalized weekday.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(long.MaxValue, 'V', 1, 1)]
    [Arguments(12_000L, 'V', 0, 0)]
    [Arguments(12_000L, 'X', 1, 1)]
    [Arguments(12_000L, 'W', -1, 0)]
    [Arguments(12_000L, 'W', 1, -1)]
    [Arguments(12_000L, 'U', 1, 7)]
    public async Task InvalidWeek(long year, char unit, int week, int day) =>
        await Assert.That(() => SqlExtendedWeeks.Day(year, year, unit, week, day)).Throws<FormatException>();
}
