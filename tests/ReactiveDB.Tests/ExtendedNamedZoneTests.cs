// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks named-zone SQL conversion beyond the CLR calendar range.</summary>
public sealed class ExtendedNamedZoneTests
{
    /// <summary>Years separated by complete 400-year Gregorian cycles.</summary>
    private static readonly string[] Years = ["2024", "12024"];

    /// <summary>Local times resolve through the same recurring rules in both years.</summary>
    /// <param name="local">Month, day and wall time.</param>
    /// <param name="utc">Expected month, day and UTC time.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("01-15 12:00:00", "01-15 17:00:00")]
    [Arguments("07-15 12:00:00", "07-15 16:00:00")]
    [Arguments("03-10 01:59:59", "03-10 06:59:59")]
    [Arguments("03-10 02:30:00", "03-10 07:30:00")]
    [Arguments("03-10 03:00:00", "03-10 07:00:00")]
    [Arguments("11-03 00:59:59", "11-03 04:59:59")]
    [Arguments("11-03 01:30:00", "11-03 06:30:00")]
    [Arguments("11-03 02:00:00", "11-03 07:00:00")]
    public async Task LocalTimesUseRecurringRules(string local, string utc)
    {
        foreach (var year in Years)
        {
            var sql = $"SELECT timezone('America/New_York', TIMESTAMP '{year}-{local}')::VARCHAR";
            await GroupingAssertions.CheckAsync(sql, [[$"{year}-{utc}+00:00"]]);
        }
    }

    /// <summary>UTC instants use the correct side of each recurring transition.</summary>
    /// <param name="utc">Month, day and UTC time.</param>
    /// <param name="local">Expected month, day and wall time.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("01-15 17:00:00", "01-15 12:00:00")]
    [Arguments("07-15 16:00:00", "07-15 12:00:00")]
    [Arguments("03-10 06:59:59", "03-10 01:59:59")]
    [Arguments("03-10 07:00:00", "03-10 03:00:00")]
    [Arguments("11-03 05:59:59", "11-03 01:59:59")]
    [Arguments("11-03 06:00:00", "11-03 01:00:00")]
    public async Task InstantsUseRecurringRules(string utc, string local)
    {
        foreach (var year in Years)
        {
            var sql = $"SELECT timezone('America/New_York', TIMESTAMPTZ '{year}-{utc}+00')::VARCHAR";
            await GroupingAssertions.CheckAsync(sql, [[$"{year}-{local}"]]);
        }
    }

    /// <summary>A gap uses its earlier offset and a repeated time uses the later occurrence.</summary>
    /// <param name="local">Input wall time.</param>
    /// <param name="rendered">Wall time after conversion to an instant and back.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("03-10 02:30:00", "03-10 03:30:00")]
    [Arguments("11-03 01:30:00", "11-03 01:30:00")]
    public async Task InfixConversionPreservesTransitionPolicy(string local, string rendered)
    {
        foreach (var year in Years)
        {
            var sql = $"SELECT ((TIMESTAMP '{year}-{local}' AT TIME ZONE 'America/New_York') AT TIME ZONE 'America/New_York')::VARCHAR";
            await GroupingAssertions.CheckAsync(sql, [[$"{year}-{rendered}"]]);
        }
    }
}
