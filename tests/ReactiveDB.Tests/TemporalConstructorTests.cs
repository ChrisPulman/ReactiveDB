// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks date, time and timestamp constructors.</summary>
public sealed class TemporalConstructorTests
{
    /// <summary>Builds temporal values from parts and epochs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartsAndEpoch()
    {
        var date = DateOnly.ParseExact("2024-02-29", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var time = TimeOnly.ParseExact("13:34:27.123456", "HH:mm:ss.ffffff", System.Globalization.CultureInfo.InvariantCulture);
        var instant = date.ToDateTime(time);
        await GroupingAssertions.CheckAsync(
            "SELECT make_timestamp(2024,2,29,23,59,59.9999999)",
            [[date.AddDays(1).ToDateTime(TimeOnly.MinValue)]]);
        var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
        const long oneTickInNanoseconds = 100;
        const string sql = "SELECT make_date(2024,2,29), make_date(struct_pack(year := 2024, month := 2, day := 29)), "
            + "make_date(0), make_date(-1), make_time(13,34,27.123456), make_timestamp(2024,2,29,13,34,27.123456), "
            + "make_timestamp(0), make_timestamp_ms(1), make_timestamp_ns(100), make_timestamp(-1)";
        await GroupingAssertions.CheckAsync(sql, [[date, date, DateOnly.FromDateTime(epoch), DateOnly.FromDateTime(epoch.AddDays(-1)), time, instant,
            epoch, new SqlExtendedTemporal(1, SqlTemporalUnit.Millisecond), new SqlExtendedTemporal(oneTickInNanoseconds, SqlTemporalUnit.Nanosecond), epoch.AddTicks(-TimeSpan.TicksPerMicrosecond)]]);
    }

    /// <summary>Propagates nulls and rejects invalid values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullAndInvalid()
    {
        const string sql = "SELECT make_date(NULL), make_date(2024,NULL,1), make_time(1,2,NULL), make_timestamp_ms(NULL), "
            + "make_date(struct_pack(year := NULL, month := 1, day := 1))";
        await GroupingAssertions.CheckAsync(sql, [[null, null, null, null, null]]);
        foreach (var query in new[]
        {
            "SELECT make_date(2023,2,29)",
            "SELECT make_date(struct_pack(year := 2024, month := 2))",
            "SELECT make_time(24,0,0)",
            "SELECT make_time(23,59,59.9999999)",
            "SELECT make_time(1,2,60)",
            "SELECT make_time(1,2,-1)",
            "SELECT make_timestamp_ms(9223372036854775807)",
            "SELECT make_timestamp(1,2)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(query, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
