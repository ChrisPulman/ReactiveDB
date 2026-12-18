// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies exact binomial arithmetic and domain checks.</summary>
public sealed class BinomialTests
{
    /// <summary>Checks ordinary coefficients and cancellation at the signed boundary.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Coefficients()
    {
        const int ten = 10;
        await GroupingAssertions.CheckAsync(
            "SELECT binom(5,2), binom(5,3), binom(0,0), binom(5,0), binom(5,5), binom(5,6), binom(NULL,1), binom(1,NULL)",
            [[(Int128)ten, (Int128)ten, (Int128)1, (Int128)1, (Int128)1, (Int128)0, null, null]]);
        const int population = 130;
        const int selection = 65;
        BigInteger expected = 1;
        for (var i = 1; i <= selection; i++)
        {
            expected = expected * (population - selection + i) / i;
        }

        await GroupingAssertions.CheckAsync("SELECT binom(130,65)", [[(Int128)expected]]);
        await Assert.That(expected * (population + 1) / (selection + 1) > (BigInteger)Int128.MaxValue).IsTrue();
        var columns = new Dictionary<string, Func<Int128, object?>> { ["v"] = static value => value };
        var row = await new[] { Int128.MaxValue }.ToAsyncEnumerable()
            .QuerySql("SELECT binom(v,1) AS a, binom(v,v) AS b FROM inputs", columns).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo(Int128.MaxValue);
        await Assert.That(row["b"]).IsEqualTo((Int128)1);
    }

    /// <summary>Checks null short circuiting, fractional operands, domain and overflow.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT binom()", "SELECT binom(1)", "SELECT binom(1,2,3)", "SELECT binom(1.5,1)", "SELECT binom(2,1.5)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }

        foreach (var sql in new[] { "SELECT binom(-1,0)", "SELECT binom(0,-1)", "SELECT binom(131,65)", "SELECT binom(9223372036854775807,4611686018427387903)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<OverflowException>();
        }
    }
}
