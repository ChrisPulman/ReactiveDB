// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks zoned ordinal parsing beyond the CLR calendar range.</summary>
public sealed class ExtendedZonedOrdinalTests
{
    /// <summary>Ordinal date, exact microseconds and numeric offset.</summary>
    private const string Layout = "%Y-%j %H:%M:%S.%f %z";

    /// <summary>Leap days and BC boundaries normalize to the expected UTC instant.</summary>
    /// <param name="input">Local timestamp with a numeric offset.</param>
    /// <param name="instant">Expected UTC timestamp literal.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("12000-366 00:00:00.123456 +01:30", "12000-12-30 22:30:00.123456+00")]
    [Arguments("12001-365 23:00:00.123456 -02:30", "12002-01-01 01:30:00.123456+00")]
    [Arguments("0000-001 00:15:00.123456 +01:00", "0002-12-31 23:15:00.123456+00 BC")]
    [Arguments("0000-366 23:59:59.999999 -00:01", "0001-01-01 00:00:59.999999+00")]
    public async Task OrdinalsNormalizeOffsets(string input, string instant)
    {
        var sql = $"SELECT strptime('{input}', '{Layout}') = TIMESTAMPTZ '{instant}' AS equal, "
            + $"epoch_us(strptime('{input}', '{Layout}')) = epoch_us(TIMESTAMPTZ '{instant}') AS same_epoch";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That((bool)row["equal"]!).IsTrue();
        await Assert.That((bool)row["same_epoch"]!).IsTrue();
    }

    /// <summary>Rejects zero, overflowing ordinals and a non-leap year's 366th day.</summary>
    /// <param name="input">Invalid ordinal timestamp.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("12001-366 00:00:00.123456 +01:00")]
    [Arguments("12000-367 00:00:00.123456 +01:00")]
    [Arguments("12000-000 00:00:00.123456 +01:00")]
    [Arguments("-0001-366 00:00:00.123456 +01:00")]
    public async Task InvalidOrdinalsFail(string input)
    {
        var database = new Database();
        var tolerant = await database.Current.QuerySql($"SELECT try_strptime('{input}', '{Layout}') AS value", CancellationToken.None).SingleAsync();
        await Assert.That(tolerant["value"]).IsNull();
        await Assert.That(async () => await database.Current.QuerySql($"SELECT strptime('{input}', '{Layout}') AS value", CancellationToken.None).SingleAsync())
            .Throws<FormatException>();
    }
}
