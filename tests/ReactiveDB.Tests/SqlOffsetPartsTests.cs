// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact local clock and offset field extraction.</summary>
public sealed class SqlOffsetPartsTests
{
    /// <summary>Checks every supported alias through scalar SQL extraction.</summary>
    /// <param name="aliases">Equivalent field names.</param>
    /// <param name="expected">Expected component.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("hour hours h hr hrs", 18L)]
    [Arguments("minute minutes m min mins", 19L)]
    [Arguments("second seconds s sec secs", 16L)]
    [Arguments("millisecond milliseconds ms msec msecs msecond mseconds", 16_210L)]
    [Arguments("microsecond microseconds us usec usecs usecond useconds", 16_210_987L)]
    [Arguments("timezone", -27_045L)]
    [Arguments("timezone_hour", -7L)]
    [Arguments("timezone_minute", -30L)]
    public async Task Aliases(string aliases, long expected)
    {
        foreach (var unit in aliases.Split(' '))
        {
            var sql = $"SELECT date_part('{unit}', TIMETZ '18:19:16.210987-07:30:45') AS part, extract({unit} FROM TIMETZ '18:19:16.210987-07:30:45') AS extracted";
            var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
            await Assert.That(row["part"]).IsEqualTo(expected);
            await Assert.That(row["extracted"]).IsEqualTo(expected);
        }
    }

    /// <summary>Checks signed minute remainders, positive offsets, midnight and end of day.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task Boundaries()
    {
        const long negativeMinutes = -30;
        const long positiveHours = 15;
        const long endOfDayHours = 24;
        var row = await new Database().Current.QuerySql(
            "SELECT date_part('timezone_minute', TIMETZ '00:00:00-00:30:59') AS negative, "
            + "date_part('timezone_hour', TIMETZ '00:00:00+15:59:59') AS positive, "
            + "date_part('hours', TIMETZ '24:00:00+00') AS ending, "
            + "date_part('seconds', TIMETZ '00:00:00+00') AS zero, "
            + "date_part(NULL, TIMETZ '00:00:00+00') AS unit, "
            + "date_part('hours', NULL) AS value, "
            + "date_part(['hours', 'timezone'], TIMETZ '24:00:00+00') AS fields", CancellationToken.None).SingleAsync();
        await Assert.That(row["negative"]).IsEqualTo(negativeMinutes);
        await Assert.That(row["positive"]).IsEqualTo(positiveHours);
        await Assert.That(row["ending"]).IsEqualTo(endOfDayHours);
        await Assert.That(row["zero"]).IsEqualTo(0L);
        await Assert.That(row["unit"]).IsNull();
        await Assert.That(row["value"]).IsNull();
        await Assert.That(SqlDateParts.IsField("timezone_minute")).IsTrue();
        await Assert.That(SqlDateParts.IsField("timezone_hour")).IsTrue();
        await Assert.That(SqlDateParts.IsField("invalid")).IsFalse();
    }

    /// <summary>Rejects calendar fields and truncation rather than discarding the offset.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidFields()
    {
        const double noonSeconds = 43_200;
        var value = TimeWithOffset.Parse("12:00:00+00");
        await Assert.That(() => SqlDateParts.Evaluate("year", value, false)).Throws<FormatException>();
        await Assert.That(() => SqlDateParts.Evaluate("hour", value, true)).Throws<FormatException>();
        await Assert.That(SqlDateParts.Evaluate("epoch", value, false)).IsEqualTo(noonSeconds);
    }
}
