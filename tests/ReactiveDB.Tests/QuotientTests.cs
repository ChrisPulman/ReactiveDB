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
}
