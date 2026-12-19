// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies quotient and remainder scalar semantics.</summary>
public sealed class QuotientTests
{
    /// <summary>Checks signed integer, floating and null results.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Scalars()
    {
        await GroupingAssertions.CheckAsync("SELECT fmod(4,2), fmod(7,2), divide(7,CAST(0 AS HUGEINT))", [[0D, 1D, null]]);
        const int threeInt = 3;
        const int negativeThree = -3;
        const double negativeHalf = -3.5;
        const double negativeFloor = -4;
        const double half = 3.5;
        await GroupingAssertions.CheckAsync("SELECT divide(-7,2), -7 / 2, fdiv(-7,2), -7 // 2, fmod(-7,2), mod(-7,2)", [[negativeThree, negativeHalf, negativeFloor, negativeThree, 1D, -1]]);
        await GroupingAssertions.CheckAsync("SELECT divide(7,2), mod(-7,2), fdiv(-7,2), fmod(-7,2)", [[threeInt, -1, negativeFloor, 1D]]);
        await GroupingAssertions.CheckAsync("SELECT 7 // 0, 7 % 0, divide(NULL,2), mod(2,NULL), fdiv(NULL,2), fmod(2,NULL)", [[null, null, null, null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT divide(CAST(7 AS DOUBLE),2), mod(CAST(7 AS DOUBLE),2)", [[half, 1D]]);
        const double three = 3;
        await GroupingAssertions.CheckAsync("SELECT divide(CAST(7 AS HUGEINT),2), mod(CAST(7 AS HUGEINT),2), fdiv(CAST(7 AS HUGEINT),2)", [[(Int128)threeInt, (Int128)1, three]]);
        foreach (var sql in new[]
        {
            "SELECT divide(TRUE,1)", "SELECT mod(1,TRUE)",
            "SELECT fdiv('x',1)", "SELECT fmod(1,'x')",
            "SELECT divide(1)", "SELECT mod(1,2,3)", "SELECT fdiv()", "SELECT fmod(1)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Retains single precision and exercises exact decimal and binary divisors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Fractional()
    {
        const float quotient = 3.5F;
        const double half = 0.5;
        await GroupingAssertions.CheckAsync(
            "SELECT a // b, a % b, fmod(a,b), fmod(a,2) FROM (SELECT CAST(7 AS FLOAT) AS a, CAST(2 AS FLOAT) AS b) AS data",
            [[quotient, 1F, 1F, 1D]]);
        await GroupingAssertions.CheckAsync("SELECT 1.0 % 2.0, 1.0 // 2.0, 1e0 % 2e0, 1e0 // 2e0", [[1M, half, 1D, half]]);
        await GroupingAssertions.CheckAsync("SELECT CAST(7 AS FLOAT) % 2, 7 % CAST(2 AS FLOAT)", [[1D, 1D]]);
    }

    /// <summary>Ensures exact widths survive division, including values beyond double precision.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task IntegerWidths()
    {
        object[] values = [(sbyte)1, (byte)1, (short)1, (ushort)1, 1, 1U, 1L, 1UL, (Int128)1];
        var columns = new Dictionary<string, Func<object, object?>> { ["n"] = static value => value };
        var rows = await values.ToAsyncEnumerable().QuerySql("SELECT divide(n,n) AS q FROM inputs", columns).ToArrayAsync();
        for (var index = 0; index < values.Length; index++)
        {
            await Assert.That(rows[index]["q"]).IsEqualTo(values[index]);
        }

        const ulong two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT CAST('18446744073709551615' AS UBIGINT) // CAST(2 AS UBIGINT), CAST('-2147483648' AS INTEGER) % -1, 1 % CAST(2 AS BIGINT)",
            [[ulong.MaxValue / two, 0, 1L]]);
        await GroupingAssertions.CheckAsync("SELECT 1 % CAST(0 AS BIGINT), CAST(7 AS DOUBLE) % 2, mod(7,CAST(2 AS DOUBLE)), fmod(1e20,3), fmod(7,-2)", [[null, 1D, 1D, 1D, -1D]]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT TRUE // TRUE", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
