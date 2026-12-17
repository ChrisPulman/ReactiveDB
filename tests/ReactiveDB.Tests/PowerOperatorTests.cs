// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks infix exponentiation binding.</summary>
public sealed class PowerOperatorTests
{
    /// <summary>Checks aliases, left associativity, signs, and arithmetic precedence.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public Task Values()
    {
        const double eight = 8;
        const double sixtyFour = 64;
        const double four = 4;
        const double quarter = 0.25;
        const double eighteen = 18;
        const double sixteen = 16;
        const double fiveTwelve = 512;
        return GroupingAssertions.CheckAsync(
        "SELECT 2^3,2**3,2^3^2,2**3**2,-2^2,-2**2,2^-2,2**-2,2*3^2,2^3*2,2*(3**2),2^(3^2),NULL^2,2**NULL,CAST(2 AS HUGEINT)^3",
        [[eight, eight, sixtyFour, sixtyFour, four, four, quarter, quarter, eighteen, sixteen, eighteen, fiveTwelve, null, null, eight]]);
    }

    /// <summary>Rejects invalid power domains and operand types.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT 0^-1", CancellationToken.None).SingleAsync()).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT true**2", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
