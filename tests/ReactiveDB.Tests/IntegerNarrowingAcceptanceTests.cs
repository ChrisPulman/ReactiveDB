// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact rounding at each finite integer narrowing boundary.</summary>
public sealed class IntegerNarrowingAcceptanceTests
{
    /// <summary>Rounds values inside the boundary and rejects a midpoint rounding outside it.</summary>
    /// <param name="type">Destination integer declaration.</param>
    /// <param name="minimum">Inclusive lower bound.</param>
    /// <param name="maximum">Inclusive upper bound.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("TINYINT", "-128", "127")]
    [Arguments("SMALLINT", "-32768", "32767")]
    [Arguments("INTEGER", "-2147483648", "2147483647")]
    [Arguments("BIGINT", "-9223372036854775808", "9223372036854775807")]
    [Arguments("UTINYINT", "0", "255")]
    [Arguments("USMALLINT", "0", "65535")]
    [Arguments("UINTEGER", "0", "4294967295")]
    [Arguments("UBIGINT", "0", "18446744073709551615")]
    public async Task RoundedBoundaries(string type, string minimum, string maximum)
    {
        var database = new Database();
        var token = CancellationToken.None;
        var lowerInside = minimum == "0" ? "-0.4" : $"{minimum}.4";
        var lowerOutside = minimum == "0" ? "-0.5" : $"{minimum}.5";
        var sql = $"SELECT CAST({lowerInside} AS {type}) = CAST('{minimum}' AS {type}) AS lower_ok, "
            + $"CAST({maximum}.4 AS {type}) = CAST('{maximum}' AS {type}) AS upper_ok, "
            + $"typeof(CAST({maximum}.4 AS {type})) AS declaration, "
            + $"TRY_CAST({lowerOutside} AS {type}) AS lower_overflow, TRY_CAST({maximum}.5 AS {type}) AS upper_overflow";
        var row = await database.Current.QuerySql(sql, token).SingleAsync();
        await Assert.That((bool)row["lower_ok"]!).IsTrue();
        await Assert.That((bool)row["upper_ok"]!).IsTrue();
        await Assert.That(row["declaration"]).IsEqualTo(type);
        await Assert.That(row["lower_overflow"]).IsNull();
        await Assert.That(row["upper_overflow"]).IsNull();
        foreach (var value in new[] { lowerOutside, $"{maximum}.5" })
        {
            await Assert.That(async () => await database.Current.QuerySql($"SELECT CAST({value} AS {type})", token).SingleAsync())
                .Throws<FormatException>();
        }
    }

    /// <summary>Checks wide integer endpoints using an exact arbitrary precision source.</summary>
    /// <param name="type">Destination integer declaration.</param>
    /// <param name="minimum">Inclusive lower bound.</param>
    /// <param name="maximum">Inclusive upper bound.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("HUGEINT", "-170141183460469231731687303715884105728", "170141183460469231731687303715884105727")]
    [Arguments("UHUGEINT", "0", "340282366920938463463374607431768211455")]
    public async Task WideBoundaries(string type, string minimum, string maximum)
    {
        var database = new Database();
        var token = CancellationToken.None;
        var row = await database.Current.QuerySql(
            $"SELECT CAST('{minimum}'::BIGNUM AS {type}) = '{minimum}'::BIGNUM AS lower_ok, "
            + $"CAST('{maximum}'::BIGNUM AS {type}) = '{maximum}'::BIGNUM AS upper_ok, "
            + $"CAST(2.5 AS {type}) = 3 AS midpoint", token).SingleAsync();
        await Assert.That((bool)row["lower_ok"]!).IsTrue();
        await Assert.That((bool)row["upper_ok"]!).IsTrue();
        await Assert.That((bool)row["midpoint"]!).IsTrue();
        foreach (var value in new[] { $"'{minimum}'::BIGNUM - 1", $"'{maximum}'::BIGNUM + 1" })
        {
            await Assert.That(async () => await database.Current.QuerySql($"SELECT CAST({value} AS {type})", token).SingleAsync())
                .Throws<FormatException>();
        }
    }

    /// <summary>Rejects adding one to the exact maximum followed by an explicit decimal narrowing cast.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DecimalMaximumAddAndNarrowOverflow()
    {
        const string maximum = "99999999999999999999999999999999999999";
        const string sql = $"SELECT CAST(CAST('{maximum}' AS DECIMAL(38,0)) + 1 AS DECIMAL(38,0))";
        await Assert.That(static async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync())
            .Throws<OverflowException>();
    }
}
