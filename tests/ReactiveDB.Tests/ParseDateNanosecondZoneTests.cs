// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact fractional seconds across numeric timezone adjustment.</summary>
public sealed class ParseDateNanosecondZoneTests
{
    /// <summary>SQL name for an instant.</summary>
    private const string AwareType = "TIMESTAMP WITH TIME ZONE";

    /// <summary>Checks both directive orders, fractional widths and signed offsets.</summary>
    /// <param name="text">Calendar input.</param>
    /// <param name="format">Layout.</param>
    /// <param name="expected">Exact epoch nanoseconds.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("1970-01-01 00:00:00.123456789 +00", "%c.%n %z", 123_456_789L)]
    [Arguments("1970-01-01 02:30:00.123456789 +0230", "%c.%n %z", 123_456_789L)]
    [Arguments("1970-01-01 00:00:00.12345678 -02:30", "%c.%n %z", 9_000_123_456_780L)]
    [Arguments("1970-01-01 +00.1", "%x %z.%n", 100_000_000L)]
    [Arguments("1970-01-01 +00.12", "%x %z.%n", 120_000_000L)]
    [Arguments("1970-01-01 +00.123", "%x %z.%n", 123_000_000L)]
    [Arguments("1970-01-01 +00.1234", "%x %z.%n", 123_400_000L)]
    [Arguments("1970-01-01 +00.12345", "%x %z.%n", 123_450_000L)]
    [Arguments("1970-01-01 +00.123456", "%x %z.%n", 123_456_000L)]
    [Arguments("1970-01-01 +00.1234567", "%x %z.%n", 123_456_700L)]
    [Arguments("19700101T000000.000000001+00", "%Y%m%dT%H%M%S.%n%z", 1L)]
    [Arguments("1969-12-31 23:59:59.999999999 +00", "%c.%n %z", -1L)]
    [Arguments("1677-09-21 00:12:43.145224193 +00", "%c.%n %z", long.MinValue + 1)]
    [Arguments("2262-04-11 23:47:16.854775806 +00", "%c.%n %z", long.MaxValue - 1)]
    [Arguments("1677-09-20 23:12:43.145224193 -01", "%c.%n %z", long.MinValue + 1)]
    [Arguments("2262-04-12 00:47:16.854775806 +01", "%c.%n %z", long.MaxValue - 1)]
    [Arguments("1970-01-01 00:00:00.123456789 UTC", "%c.%n %Z", 123_456_789L)]
    [Arguments("1970-01-01 00:00:00.000000001+2359", "%c.%n%z", -86_339_999_999_999L)]
    [Arguments("1970-01-01 00:00:00.000000001-23:59", "%c.%n%z", 86_340_000_000_001L)]
    [Arguments("1970-01-01 00:00:00.000000001%+00end", "%c.%n%%%zend", 1L)]
    public async Task Exact(string text, string format, long expected)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT strptime('{text}','{format}') AS v, try_strptime('{text}','{format}') AS t",
            CancellationToken.None).SingleAsync();
        var value = new NanosecondTimestamp(expected, true);
        await Assert.That(row["v"]).IsEqualTo(value);
        await Assert.That(row["t"]).IsEqualTo(value);
    }

    /// <summary>Rejects overflow, reserved counts and malformed fields.</summary>
    /// <param name="text">Invalid input.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("1677-09-21 00:12:43.145224192 +00")]
    [Arguments("2262-04-11 23:47:16.854775807 +00")]
    [Arguments("1677-09-21 00:12:43.145224193 +01")]
    [Arguments("2262-04-11 23:47:16.854775806 -01")]
    [Arguments("12000-01-01 00:00:00.1 +00")]
    [Arguments("0001-01-01 00:00:00.1 +00")]
    [Arguments("9999-01-01 00:00:00.1 +00")]
    [Arguments("999999-01-01 00:00:00.1 +00")]
    [Arguments("1970-01-01 00:00:00.1234567890 +00")]
    [Arguments("1970-01-01 00:00:00. +00")]
    [Arguments("1970-01-01 00:00:00.x +00")]
    [Arguments("1970-01-01 00:00:00.1 +24")]
    [Arguments("1970-01-01 00:00:00.1 +01:60")]
    [Arguments("1970-02-30 00:00:00.1 +00")]
    public async Task Invalid(string text)
    {
        await GroupingAssertions.CheckAsync($"SELECT try_strptime('{text}','%c.%n %z')", [[null]]);
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT strptime('{text}','%c.%n %z')", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Invalid layouts remain errors in the tolerant parser.</summary>
    /// <param name="format">Invalid layout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("%n %n %z")]
    [Arguments("%-n %z")]
    [Arguments("%n %z %z")]
    [Arguments("%n %z %")]
    [Arguments("%n %Y")]
    public async Task InvalidLayout(string format) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT try_strptime('1 +00','{format}')", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Format lists preserve aware precision even when an unzoned layout matches first.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ListPromotion()
    {
        const string formats = "['%c.%n','%c.%n %z']";
        var row = await new Database().Current.QuerySql(
            $"SELECT strptime('1970-01-01 00:00:00.000000001',{formats}) AS v, typeof(try_strptime(NULL,{formats})) AS t",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(new NanosecondTimestamp(1, true));
        await Assert.That(row["t"]).IsEqualTo(AwareType);
        await GroupingAssertions.CheckAsync(
            "SELECT strptime('1970',['%Y','%Y %z']), strptime('1970 +00',['%Y','%Y %z'])",
            [[DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch]]);
    }

    /// <summary>Formatting retains exact digits and aware metadata.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Formatting()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT strptime('1970-01-01 02:30:00.123456789 +0230','%c.%n %z')::VARCHAR, typeof(strptime('1970-01-01 02:30:00.123456789 +0230','%c.%n %z'))",
            [["1970-01-01 00:00:00.123456789+00:00", AwareType]]);
        var row = await new Database().Current.QuerySql("DESCRIBE SELECT try_strptime(NULL,'%c.%n %z') AS v WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo(AwareType);
    }

    /// <summary>Runtime format selection retains the aware type as layouts alternate.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DynamicMetadata() => GroupingAssertions.CheckAsync(
        "SELECT typeof(strptime(CASE WHEN i%2=0 THEN '1970-01-01 00:00:00.000000001+00' ELSE '1970-01-01 00:00:00+00.000000001' END, "
        + "CASE WHEN i%2=0 THEN '%c.%n%z' ELSE '%c%z.%n' END)) FROM range(3) t(i)",
        [[AwareType], [AwareType], [AwareType]]);
}
