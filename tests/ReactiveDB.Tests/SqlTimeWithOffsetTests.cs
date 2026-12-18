// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises offset clock expressions through SQL.</summary>
public sealed class SqlTimeWithOffsetTests
{
    /// <summary>Checks aliases, inspection and sortable keys.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task OffsetExpressions()
    {
        const ulong expectedKey = 2_494_691_656_335_442_799UL;
        const string sql = "SELECT CAST('18:18:16.21-07:00' AS TIME WITH TIME ZONE) AS value, "
            + "TYPEOF(TIMETZ '18:18:16.21-07:00') AS kind, "
            + "TIMETZ_BYTE_COMPARABLE(TIMETZ '18:18:16.21-07:00') AS key, "
            + "TIMETZ_BYTE_COMPARABLE(NULL) AS missing";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["kind"]).IsEqualTo("TIME WITH TIME ZONE");
        await Assert.That(row["key"]).IsEqualTo(expectedKey);
        await Assert.That(row["missing"]).IsNull();
    }

    /// <summary>Checks invalid tolerant conversions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidConversions()
    {
        var row = await new Database().Current.QuerySql("SELECT TRY_CAST('invalid' AS TIMETZ) AS text, TRY_CAST(1 AS TIMETZ) AS number", CancellationToken.None).SingleAsync();
        await Assert.That(row["text"]).IsNull();
        await Assert.That(row["number"]).IsNull();
    }

    /// <summary>Checks ordering, equality, formatting and multiword literals.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task CompareAndFormat()
    {
        const string sql = "SELECT TIME WITH TIME ZONE '12:00:00+02:00' < TIMETZ '12:00:00+01:00' AS ordered, "
            + "TIMETZ '12:00:00+02:00' = TIMETZ '12:00:00+02:00' AS equal, "
            + "TIMETZ '12:00:00+02:00'::VARCHAR AS formatted";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["ordered"]!).IsTrue();
        await Assert.That((bool)row["equal"]!).IsTrue();
        await Assert.That(row["formatted"]).IsEqualTo("12:00:00.000000+02:00:00");
    }

    /// <summary>Checks invalid sort key calls and carrier identity conversions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ErrorPaths()
    {
        var value = TimeWithOffset.Parse("12:00:00+02:00");
        await Assert.That(SqlTimeWithOffset.Convert(value)).IsEqualTo(value);
        await Assert.That(static () => SqlTimeWithOffset.Bind<int>("TIMETZ_BYTE_COMPARABLE", [])).Throws<FormatException>();
        var invalid = SqlTimeWithOffset.Bind<int>("TIMETZ_BYTE_COMPARABLE", [static _ => 1])!;
        await Assert.That(() => invalid(0)).Throws<FormatException>();
    }
}
