// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ordinal and week-based timestamp input.</summary>
public sealed class CalendarInputTests
{
    /// <summary>Applies calendar offsets while preserving clocks and explicit dates.</summary>
    /// <param name="text">Input.</param>
    /// <param name="layout">SQL layout.</param>
    /// <param name="expected">Expected ISO timestamp.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("2024-060", "%Y-%j", "2024-02-29")]
    [Arguments("366/24", "%j/%y", "2024-12-31")]
    [Arguments("1", "%-j", "1900-01-01")]
    [Arguments("2020-W53-5", "%G-W%V-%u", "2021-01-01")]
    [Arguments("2025011", "%G%V%u", "2024-12-30")]
    [Arguments("2025", "%G", "2024-12-30")]
    [Arguments("01-7", "%V-%u", "1900-01-07")]
    [Arguments("2021-01-0", "%Y-%U-%w", "2021-01-03")]
    [Arguments("2021-01-0", "%Y-%W-%w", "2021-01-10")]
    [Arguments("2021-00", "%Y-%W", "2020-12-28")]
    [Arguments("2023-01", "%Y-%U", "2023-01-01")]
    [Arguments("2024-001 02:03:04.567", "%Y-%j %T.%g", "2024-01-01 02:03:04.567")]
    [Arguments("2024-001 02:03:04.123456", "%Y-%j %X.%f", "2024-01-01 02:03:04.123456")]
    [Arguments("2024-001 02:03:04.123456789", "%Y-%j %H:%M:%S.%n", "2024-01-01 02:03:04.1234567")]
    [Arguments("1:23 001 2024", "%-H:%-M %j %Y", "2024-01-01 01:23:00")]
    [Arguments("2024-01-03 001", "%x %j", "2024-01-03")]
    [Arguments("2024-01-03 01:02:03 3", "%c %w", "2024-01-03 01:02:03")]
    [Arguments("2024-01-03 3", "%Y-%m-%d %u", "2024-01-03")]
    [Arguments("03 January 2024 3", "%d %B %Y %w", "2024-01-03")]
    [Arguments("2024%060", "%Y%%%j", "2024-02-29")]
    [Arguments("2", "%u", "1900-01-01")]
    public async Task Valid(string text, string layout, string expected)
    {
        var date = DateTime.Parse(expected, System.Globalization.CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync($"SELECT strptime('{text}','{layout}'), try_strptime('{text}','{layout}')", [[date, date]]);
    }

    /// <summary>Checks invalid data in both strict and tolerant calls.</summary>
    /// <param name="text">Input value.</param>
    /// <param name="layout">Layout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("2023-366", "%Y-%j")]
    [Arguments("2024-000", "%Y-%j")]
    [Arguments("2024-367", "%Y-%j")]
    [Arguments("2024-001-001", "%Y-%j-%j")]
    [Arguments("2024-01", "%Y-%V")]
    [Arguments("2024-01", "%G-%U")]
    [Arguments("2024-2024", "%G-%G")]
    [Arguments("2024-1-2", "%G-%u-%u")]
    [Arguments("2024-0", "%G-%u")]
    [Arguments("2024-8", "%G-%u")]
    [Arguments("0000-01", "%G-%V")]
    [Arguments("2024-00", "%G-%V")]
    [Arguments("2024-54", "%G-%V")]
    [Arguments("2024-54", "%Y-%W")]
    [Arguments("2024-xx", "%Y-%U")]
    [Arguments("2024-01-7", "%Y-%U-%w")]
    [Arguments("2024-01-x", "%Y-%U-%w")]
    [Arguments("2024-01-x", "%Y-%W-%u")]
    [Arguments("9999-53-7", "%G-%V-%u")]
    [Arguments("0001-00-1", "%Y-%W-%w")]
    [Arguments("2024-", "%Y-%j")]
    [Arguments("2024/1", "%Y-%j")]
    [Arguments("2024", "%Y-%j")]
    [Arguments("x", "%Y-%j")]
    [Arguments("1", "%j%-H")]
    [Arguments("1", "%j%B")]
    public async Task Invalid(string text, string layout)
    {
        var args = $"('{text}','{layout}')";
        await GroupingAssertions.CheckAsync($"SELECT try_strptime{args}", [[null]]);
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT strptime{args}", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Moves to the next format after the ordinal layout fails.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Formats()
    {
        const int width = 150;
        var prefix = new string('X', width);
        await GroupingAssertions.CheckAsync($"SELECT try_strptime('{prefix}2024-060','{prefix}%Y-%j')", [[DateTime.Parse("2024-02-29", System.Globalization.CultureInfo.InvariantCulture)]]);
        var row = await new Database().Current.QuerySql("SELECT strptime('2021-01-1',['%Y-%j','%G-%V-%u']) AS d", CancellationToken.None).SingleAsync();
        await Assert.That(row["d"]).IsEqualTo(DateTime.Parse("2021-01-04", System.Globalization.CultureInfo.InvariantCulture));
    }
}
