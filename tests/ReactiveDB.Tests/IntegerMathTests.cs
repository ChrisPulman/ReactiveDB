// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer arithmetic functions.</summary>
public sealed class IntegerMathTests
{
    /// <summary>Checks aliases, signs, zero and factorial limits.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Functions()
    {
        const long six = 6;
        const long twelve = 12;
        await GroupingAssertions.CheckAsync(
            "SELECT gcd(-12,18), greatest_common_divisor(0,12), lcm(-4,6), least_common_multiple(0,0), "
            + "gcd(NULL,1), lcm(1,NULL), factorial(NULL), factorial(0), factorial(1), factorial(3)",
            [[six, twelve, twelve, 0L, null, null, null, (Int128)1, (Int128)1, (Int128)six]]);
        await GroupingAssertions.CheckAsync("SELECT 3!, NULL!, 0!, 1 WHERE 2 != 3", [[(Int128)six, null, (Int128)1, 1]]);
        var inputs = new[] { Int128.MaxValue };
        var columns = new Dictionary<string, Func<Int128, object?>> { ["v"] = static row => row };
        var row = await inputs.ToAsyncEnumerable().QuerySql("SELECT gcd(v,v) AS g, lcm(v,1) AS l FROM inputs", columns).SingleAsync();
        await Assert.That(row["g"]).IsEqualTo(Int128.MaxValue);
        await Assert.That(row["l"]).IsEqualTo(Int128.MaxValue);
    }

    /// <summary>Rejects invalid input and checks overflow.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT gcd(1)", "SELECT factorial(1,2)", "SELECT gcd(1.5,2)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }

        foreach (var sql in new[] { "SELECT factorial(-1)", "SELECT factorial(34)", "SELECT lcm(9223372036854775807,2)", "SELECT gcd(-9223372036854775808,0)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        }
    }
}
