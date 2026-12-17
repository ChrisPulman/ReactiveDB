// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the SQL format language and temporal coercions.</summary>
public sealed class DateFormatTests
{
    /// <summary>Formats dates in both argument orders across ISO year boundaries.</summary>
    /// <param name="date">ISO date.</param>
    /// <param name="format">Requested fields.</param>
    /// <param name="expected">Rendered text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("2021-01-01", "%a %A %w %u %G-W%V %U %W %j %-j", "Fri Friday 5 5 2020-W53 00 00 001 1")]
    [Arguments("2021-01-03", "%w %u %U %W", "0 7 01 00")]
    [Arguments("2021-01-04", "%w %u %U %W", "1 1 01 01")]
    [Arguments("2024-12-30", "%Y %G %V %j", "2024 2025 01 365")]
    [Arguments("2004-02-09", "%b %h %B %d %m %Y %y %-d %-m %-y", "Feb Feb February 09 02 2004 04 9 2 4")]
    [Arguments("2000-02-29", "%c %x %X %T %p %% %z [%Z]", "2000-02-29 00:00:00 2000-02-29 00:00:00 00:00:00 AM % +00 []")]
    [Arguments("2000-02-29", "", "")]
    [Arguments("2000-02-29", "%c", "2000-02-29 00:00:00")]
    [Arguments("2000-02-29", "%Y-%m-%d %H:%M:%S", "2000-02-29 00:00:00")]
    [Arguments("2000-02-29", "%Y-%m-%d", "2000-02-29")]
    [Arguments("2000-02-29", "%x", "2000-02-29")]
    [Arguments("2000-02-29", "%X", "00:00:00")]
    [Arguments("2000-02-29", "%T", "00:00:00")]
    [Arguments("2000-02-29", "%H:%M:%S", "00:00:00")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Dates(string date, string format, string expected) =>
        GroupingAssertions.CheckAsync($"SELECT strftime(DATE '{date}','{format}'), strftime('{format}', DATE '{date}')", [[expected, expected]]);

    /// <summary>Preserves non-ASCII text across buffer growth.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public Task LongPattern()
    {
        const int length = 256;
        var prefix = new string('月', length);
        return GroupingAssertions.CheckAsync($"SELECT strftime(DATE '2024-02-29','{prefix}%Y年')", [[$"{prefix}2024年"]]);
    }

    /// <summary>Exercises fractional seconds, row-specific formats and SQL nulls.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Clock()
    {
        const string query = "SELECT strftime(TIMESTAMP '2020-02-29 15:02:08.123456', '%H %I %M %S %p %-H %-I %-M %-S %g %f %n')";
        await GroupingAssertions.CheckAsync(query, [["15 03 02 08 PM 15 3 2 8 123 123456 123456000"]]);
        await GroupingAssertions.CheckAsync("SELECT strftime(NULL,'%Y'), strftime(current_date,NULL)", [[null, null]]);
        await GroupingAssertions.CheckAsync("SELECT strftime(DATE '2020-02-29', col0) FROM (VALUES ('%Y'), ('%B')) t", [["2020"], ["February"]]);
    }

    /// <summary>Rejects invalid types and unsupported codes.</summary>
    /// <param name="arguments">SQL arguments.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("DATE '2020-01-01','%'")]
    [Arguments("DATE '2020-01-01','%-'")]
    [Arguments("DATE '2020-01-01','%-B'")]
    [Arguments("DATE '2020-01-01','%q'")]
    [Arguments("DATE '2020-01-01','%Q'")]
    [Arguments("DATE '2020-01-01','%v'")]
    [Arguments("DATE '2020-01-01','%!'")]
    [Arguments("1,'%Y'")]
    [Arguments("DATE '2020-01-01',1")]
    [Arguments("DATE '2020-01-01'")]
    public async Task Invalid(string arguments) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT strftime({arguments})", CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
