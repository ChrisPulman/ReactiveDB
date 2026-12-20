// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks aligned calendar and elapsed buckets.</summary>
public sealed class TimeBucketTests
{
    /// <summary>Checks date grids, offsets and origins on either side of the anchor.</summary>
    /// <param name="expression">Bucket expression.</param>
    /// <param name="expected">Expected date.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("time_bucket(INTERVAL '2 months',DATE '1992-04-20')", "1992-03-01")]
    [Arguments("time_bucket(INTERVAL '2 weeks',DATE '1992-04-20')", "1992-04-20")]
    [Arguments("time_bucket(INTERVAL '2 months',DATE '1992-04-20',INTERVAL '1 month')", "1992-04-01")]
    [Arguments("time_bucket(INTERVAL '2 weeks',DATE '1992-04-20',DATE '1992-04-01')", "1992-04-15")]
    [Arguments("time_bucket(INTERVAL '2 months',DATE '2000-02-20',DATE '2000-02-15')", "2000-02-01")]
    public async Task Calendar(string expression, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT {expression} AS b", CancellationToken.None).SingleAsync();
        await Assert.That(row["b"]).IsEqualTo(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Checks fixed subsecond and offset alignment.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Timestamp()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT time_bucket(INTERVAL '1 hour',TIMESTAMP '1999-12-31 23:59:59'), "
            + "time_bucket(INTERVAL '1 hour',TIMESTAMP '2000-01-03 01:45:00',INTERVAL '30 minutes')",
            [[DateTime.Parse("1999-12-31 23:00:00", System.Globalization.CultureInfo.InvariantCulture),
              DateTime.Parse("2000-01-03 01:30:00", System.Globalization.CultureInfo.InvariantCulture)]]);
        await GroupingAssertions.CheckAsync(
            "SELECT time_bucket(NULL,DATE '2024-01-01'), time_bucket(INTERVAL '1 day',NULL), time_bucket(INTERVAL '1 day',DATE '2024-01-01',NULL)",
            [[null, null, null]]);
    }

    /// <summary>Uses the offset at the local bucket boundary even when the input crosses a transition.</summary>
    /// <param name="width">Local bucket width.</param>
    /// <param name="input">UTC timestamp.</param>
    /// <param name="zone">IANA name.</param>
    /// <param name="expected">UTC boundary.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("1 day", "2024-03-10 19:00:00+00", "America/New_York", "2024-03-10 05:00:00+00:00")]
    [Arguments("1 day", "2024-11-03 19:00:00+00", "America/New_York", "2024-11-03 04:00:00+00:00")]
    [Arguments("2 hours", "2024-03-10 07:30:00+00", "America/New_York", "2024-03-10 07:00:00+00:00")]
    [Arguments("1 hour", "2024-11-03 06:30:00+00", "America/New_York", "2024-11-03 06:00:00+00:00")]
    [Arguments("2 months", "2024-04-22 10:30:00+00", "Asia/Kathmandu", "2024-02-29 18:15:00+00:00")]
    [Arguments("1 day", "infinity", "UTC", "infinity")]
    public async Task Zoned(string width, string input, string zone, string expected)
    {
        var sql = $"SELECT time_bucket(INTERVAL '{width}', TIMESTAMPTZ '{input}', '{zone}')::VARCHAR AS b";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["b"]).IsEqualTo(expected);
    }

    /// <summary>Rejects unsupported widths and operand kinds.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT time_bucket()",
            "SELECT time_bucket(INTERVAL '1 day', DATE '2024-01-01', 'UTC')",
            "SELECT time_bucket(INTERVAL '1 day', TIMESTAMPTZ '2024-01-01 00:00:00+00', 'Invalid/Zone')",
            "SELECT time_bucket(1,DATE '2024-01-01')",
            "SELECT time_bucket(INTERVAL '0 days',DATE '2024-01-01')",
            "SELECT time_bucket(INTERVAL '-1 month',DATE '2024-01-01')",
            "SELECT time_bucket(INTERVAL '1 month 1 day',DATE '2024-01-01')",
            "SELECT time_bucket(INTERVAL '1 day',TIME '01:00:00')",
            "SELECT time_bucket(INTERVAL '1 day',DATE '2024-01-01',1)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
