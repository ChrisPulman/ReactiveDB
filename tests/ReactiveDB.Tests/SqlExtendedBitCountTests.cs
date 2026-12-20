// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bit counts for unsigned wide and arbitrary precision integers.</summary>
public sealed class SqlExtendedBitCountTests
{
    /// <summary>Maximum unsigned 128-bit value in decimal notation.</summary>
    private const string UnsignedMaximum = "340282366920938463463374607431768211455";

    /// <summary>Unsigned value with the highest and lowest bits set.</summary>
    private const string UnsignedSparse = "170141183460469231731687303715884105729";

    /// <summary>A 129-bit value with every bit set.</summary>
    private const string BigDense = "680564733841876926926749214863536422911";

    /// <summary>Checks the unsigned range and the short result width.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsignedWideCounts()
    {
        const short zero = 0;
        const short one = 1;
        const short two = 2;
        const short allBits = 128;
        const string sql = $"SELECT bit_count(0::UHUGEINT), bit_count(1::UHUGEINT), bit_count('{UnsignedSparse}'::UHUGEINT), bit_count('{UnsignedMaximum}'::UHUGEINT)";
        await GroupingAssertions.CheckAsync(sql, [[zero, one, two, allBits]]);
        var row = await new Database().Current.QuerySql($"SELECT bit_count('{UnsignedMaximum}'::UHUGEINT) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsTypeOf<short>();
    }

    /// <summary>Counts the magnitude of positive and negative arbitrary precision integers as int values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BigIntegerMagnitudeCounts()
    {
        const int zero = 0;
        const int one = 1;
        const int two = 2;
        const int allBits = 129;
        const string sql = "SELECT bit_count(0::BIGNUM), bit_count(1::BIGNUM), bit_count((-1)::BIGNUM), "
            + "bit_count(5::BIGNUM), bit_count((-5)::BIGNUM), "
            + $"bit_count('{BigDense}'::BIGNUM), bit_count('-{BigDense}'::BIGNUM)";
        await GroupingAssertions.CheckAsync(sql, [[zero, one, one, two, two, allBits, allBits]]);
        var row = await new Database().Current.QuerySql($"SELECT bit_count('{BigDense}'::BIGNUM) AS result", CancellationToken.None).SingleAsync();
        await Assert.That(row["result"]).IsTypeOf<int>();
    }
}
