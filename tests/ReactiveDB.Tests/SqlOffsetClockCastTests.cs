// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks wall clock casts and deterministic UTC attachment.</summary>
public sealed class SqlOffsetClockCastTests
{
    /// <summary>Checks regular, boundary and null clock conversions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ClockCasts()
    {
        const string sql = "SELECT TIMETZ '12:34:56.123456-05:30'::TIME AS local, TIME '12:34:56.123456'::TIMETZ AS zoned, "
            + "TIMETZ '24:00:00+02:00'::TIME::VARCHAR AS boundary, TIMETZ '24:00:00+02:00'::TIME::TIMETZ AS roundtrip, "
            + "NULL::TIMETZ::TIME AS missing, TIME '24:00:00' > TIME '23:59:59' AS after, TIME '23:59:59' < TIME '24:00:00' AS before, "
            + "TIME '24:00:00' = TIME '24:00:00' AS equal";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["local"]).IsEqualTo(TimeOnly.Parse("12:34:56.123456", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(row["zoned"]).IsEqualTo(TimeWithOffset.Parse("12:34:56.123456+00:00"));
        await Assert.That(row["boundary"]).IsEqualTo("24:00:00");
        await Assert.That(row["roundtrip"]).IsEqualTo(TimeWithOffset.Parse("24:00:00+00:00"));
        await Assert.That(row["missing"]).IsNull();
        await Assert.That((bool)row["after"]!).IsTrue();
        await Assert.That((bool)row["before"]!).IsTrue();
        await Assert.That((bool)row["equal"]!).IsTrue();
        await Assert.That(SqlTemporal.Time(default(SqlEndOfDay))).IsEqualTo(default(SqlEndOfDay));
        await Assert.That(SqlTemporal.Time(1)).IsNull();
        await Assert.That(static () => SqlComparison.Compare(default(SqlEndOfDay), "invalid")).Throws<InvalidOperationException>();
        var boundary = await new Database().Current.QuerySql("SELECT TYPEOF(TIME '24:00:00') AS kind, TIME '24:00:00'::TIME::VARCHAR AS text", CancellationToken.None).SingleAsync();
        await Assert.That(boundary["kind"]).IsEqualTo("TIME");
        await Assert.That(boundary["text"]).IsEqualTo("24:00:00");
    }
}
