// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks the embedded IANA time zone database against known transitions.</summary>
/// <remarks>Expected offsets were checked against <c>zdump</c> for the same zones; host time zone data is not used because Windows lacks IANA history.</remarks>
public sealed class IanaZoneTests
{
    /// <summary>Nanoseconds in one second.</summary>
    private const long Second = 1_000_000_000;

    /// <summary>Finds the offset at historical, current and far-future instants.</summary>
    /// <param name="zone">Zone or link name.</param>
    /// <param name="instant">UTC instant.</param>
    /// <param name="seconds">Expected offset in seconds.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Europe/London", "1800-01-01T00:00:00", -75)]
    [Arguments("Europe/London", "1847-12-01T00:01:15", 0)]
    [Arguments("Europe/London", "1970-01-15T12:00:00", 3600)]
    [Arguments("Europe/London", "1971-10-31T01:59:59", 3600)]
    [Arguments("Europe/London", "1971-10-31T02:00:00", 0)]
    [Arguments("Europe/London", "1974-03-17T02:00:00", 3600)]
    [Arguments("Asia/Kolkata", "1854-01-01T00:00:00", 21_208)]
    [Arguments("Asia/Kolkata", "1900-01-01T00:00:00", 19_270)]
    [Arguments("Asia/Kolkata", "1942-06-01T00:00:00", 19_800)]
    [Arguments("Asia/Kolkata", "1943-01-01T00:00:00", 23_400)]
    [Arguments("Asia/Kolkata", "2024-01-01T00:00:00", 19_800)]
    [Arguments("America/Sao_Paulo", "2018-12-01T00:00:00", -7200)]
    [Arguments("America/Sao_Paulo", "2019-12-01T00:00:00", -10_800)]
    [Arguments("America/Sao_Paulo", "2400-01-01T00:00:00", -10_800)]
    [Arguments("Australia/Lord_Howe", "2024-01-15T00:00:00", 39_600)]
    [Arguments("Australia/Lord_Howe", "2024-07-15T00:00:00", 37_800)]
    [Arguments("Pacific/Apia", "2011-12-30T09:59:59", -36_000)]
    [Arguments("Pacific/Apia", "2011-12-30T10:00:00", 50_400)]
    [Arguments("Pacific/Apia", "2024-01-01T00:00:00", 46_800)]
    [Arguments("Europe/Moscow", "2012-01-01T00:00:00", 14_400)]
    [Arguments("Europe/Moscow", "2015-01-01T00:00:00", 10_800)]
    [Arguments("America/New_York", "1883-11-18T16:59:59", -17_762)]
    [Arguments("America/New_York", "1950-07-01T00:00:00", -14_400)]
    [Arguments("America/New_York", "2400-03-12T06:59:59", -18_000)]
    [Arguments("America/New_York", "2400-03-12T07:00:00", -14_400)]
    [Arguments("America/New_York", "9999-12-31T23:59:59", -18_000)]
    [Arguments("US/Eastern", "2006-04-02T07:00:00", -14_400)]
    [Arguments("asia/calcutta", "1943-01-01T00:00:00", 23_400)]
    [Arguments("Australia/Sydney", "2400-01-01T00:00:00", 39_600)]
    [Arguments("Europe/Dublin", "2024-01-15T00:00:00", 0)]
    [Arguments("Europe/Dublin", "2024-07-15T00:00:00", 3600)]
    [Arguments("Etc/GMT+5", "1900-01-01T00:00:00", -18_000)]
    [Arguments("Etc/GMT-14", "2024-01-01T00:00:00", 50_400)]
    [Arguments("UTC", "2024-01-01T00:00:00", 0)]
    public async Task Offsets(string zone, string instant, int seconds)
    {
        var utc = DateTime.Parse(instant, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        var nanos = (Int128)new DateTimeOffset(utc, TimeSpan.Zero).ToUnixTimeSeconds() * Second;
        await Assert.That(SqlZoneRules.Find(zone)!.UtcOffset(nanos)).IsEqualTo(seconds * Second);
    }

    /// <summary>Resolves repeated and skipped wall-clock times, including half-hour changes and a whole skipped day.</summary>
    /// <param name="zone">Zone name.</param>
    /// <param name="local">Wall-clock time.</param>
    /// <param name="seconds">Expected offset in seconds.</param>
    /// <param name="skipped">Whether the time falls in a gap.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("Australia/Lord_Howe", "2024-10-06T02:15:00", 37_800, true)]
    [Arguments("Australia/Lord_Howe", "2024-04-07T01:45:00", 37_800, false)]
    [Arguments("Pacific/Apia", "2011-12-30T12:00:00", -36_000, true)]
    [Arguments("Pacific/Apia", "2011-12-31T12:00:00", 50_400, false)]
    [Arguments("Europe/Dublin", "2024-10-27T01:30:00", 0, false)]
    [Arguments("America/New_York", "2024-03-10T01:00:00", -18_000, false)]
    [Arguments("America/New_York", "2024-03-10T02:30:00", -18_000, true)]
    [Arguments("America/New_York", "2024-11-03T01:30:00", -18_000, false)]
    public async Task LocalTimes(string zone, string local, int seconds, bool skipped)
    {
        var wall = DateTime.Parse(local, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        var nanos = (Int128)new DateTimeOffset(wall, TimeSpan.Zero).ToUnixTimeSeconds() * Second;
        var offset = SqlZoneRules.Find(zone)!.LocalOffset(nanos, out var gap);
        await Assert.That(offset).IsEqualTo(seconds * Second);
        await Assert.That(gap).IsEqualTo(skipped);
    }

    /// <summary>Repeats the recurring rules every Gregorian cycle, however far ahead.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecurringRulesRepeat()
    {
        const long cycleSeconds = 146_097L * 86_400;
        const int cycles = 1_000_000;
        const long daylight = -14_400 * Second;
        const long localMean = -17_762 * Second;
        var zone = SqlZoneRules.Find("America/New_York")!;
        var summer = (Int128)new DateTimeOffset(2024, 7, 4, 12, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds() * Second;
        var far = summer + ((Int128)cycleSeconds * Second * cycles);
        await Assert.That(zone.UtcOffset(far)).IsEqualTo(daylight);
        await Assert.That(zone.UtcOffset(Int128.MinValue >> 1)).IsEqualTo(localMean);
    }

    /// <summary>Reports the release and rejects unknown names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task VersionAndUnknownNames()
    {
        await Assert.That(SqlZoneRules.Version).IsEqualTo("2025b");
        await Assert.That(SqlZoneRules.Find("Mars/Base")).IsNull();
        await Assert.That(SqlZoneRules.Find("US/Eastern")).IsSameReferenceAs(SqlZoneRules.Find("AMERICA/NEW_YORK"));
        var snapshot = new Database().Current;
        var error = await Assert.That(async () => await snapshot.QuerySql("SELECT timezone('Mars/Base', TIMESTAMP '2024-01-01 00:00:00')", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
        await Assert.That(error!.Message).Contains("IANA 2025b");
    }
}
