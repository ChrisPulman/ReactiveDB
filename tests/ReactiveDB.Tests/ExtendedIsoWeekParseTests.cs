// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ISO week-date parsing outside the CLR calendar range.</summary>
public sealed class ExtendedIsoWeekParseTests
{
    /// <summary>Parses ISO dates at the start and end of extended calendar years.</summary>
    /// <param name="input">ISO week-date input.</param>
    /// <param name="expected">Expected timestamp text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("11999-W52-6", "12000-01-01 00:00:00")]
    [Arguments("12000-W01-1", "12000-01-03 00:00:00")]
    [Arguments("12000-W52-7", "12000-12-31 00:00:00")]
    [Arguments("12001-W01-1", "12001-01-01 00:00:00")]
    [Arguments("12004-W53-7", "12005-01-02 00:00:00")]
    [Arguments("12001-W53-1", "12001-12-31 00:00:00")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExtendedDates(string input, string expected) =>
        GroupingAssertions.CheckAsync(
            $"SELECT strptime('{input}','%G-W%V-%u')::VARCHAR, try_strptime('{input}','%G-W%V-%u')::VARCHAR",
            [[expected, expected]]);

    /// <summary>Applies numeric and named zones after resolving the extended ISO calendar date.</summary>
    /// <param name="input">ISO week-date and zone.</param>
    /// <param name="format">Parsing layout.</param>
    /// <param name="expected">Expected UTC timestamp text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("12000-W01-1 +02", "%G-W%V-%u %z", "12000-01-02 22:00:00+00:00")]
    [Arguments("11999-W52-6 -02", "%G-W%V-%u %z", "12000-01-01 02:00:00+00:00")]
    [Arguments("12004-W53-7 UTC", "%G-W%V-%u %Z", "12005-01-02 00:00:00+00:00")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExtendedZones(string input, string format, string expected) =>
        GroupingAssertions.CheckAsync(
            $"SELECT strptime('{input}','{format}')::VARCHAR, try_strptime('{input}','{format}')::VARCHAR",
            [[expected, expected]]);

    /// <summary>Rejects invalid ISO week and weekday fields in zoned and unzoned input.</summary>
    /// <param name="input">Invalid ISO week-date input.</param>
    /// <param name="format">Parsing layout.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("12000-W00-1", "%G-W%V-%u")]
    [Arguments("12000-W54-1", "%G-W%V-%u")]
    [Arguments("12000-W01-0", "%G-W%V-%u")]
    [Arguments("12000-W01-8", "%G-W%V-%u")]
    [Arguments("12000-W54-1 +00", "%G-W%V-%u %z")]
    [Arguments("12000-W01-0 UTC", "%G-W%V-%u %Z")]
    public async Task InvalidFields(string input, string format)
    {
        var arguments = $"('{input}','{format}')";
        await GroupingAssertions.CheckAsync($"SELECT try_strptime{arguments}", [[null]]);
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT strptime{arguments}", CancellationToken.None).SingleAsync())
            .Throws<FormatException>();
    }
}
