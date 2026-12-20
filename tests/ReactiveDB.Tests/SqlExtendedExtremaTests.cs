// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks exact promotion of extended scalar extrema.</summary>
public sealed class SqlExtendedExtremaTests
{
    /// <summary>Promotes mixed integers without discarding low bits.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MixedIntegers()
    {
        const int shift = 100;
        const int two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT greatest(CAST('1267650600228229401496703205376' AS BIGNUM),1), "
            + "least(CAST('340282366920938463463374607431768211455' AS UHUGEINT),-1), greatest(CAST(2 AS UHUGEINT),CAST(1 AS HUGEINT))",
            [[BigInteger.One << shift, -BigInteger.One, new BigInteger(two)]]);
    }

    /// <summary>Retains matching unsigned and arbitrary precision carriers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MatchingCarriers()
    {
        const int two = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT greatest(CAST(1 AS UHUGEINT),CAST(2 AS UHUGEINT)), least(CAST(1 AS BIGNUM),CAST(2 AS BIGNUM))",
            [[(UInt128)two, BigInteger.One]]);
    }

    /// <summary>Promotes mixed decimal operands in the exact coefficient domain.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MixedDecimals()
    {
        const decimal expected = 2.5M;
        const decimal smaller = 2M;
        await GroupingAssertions.CheckAsync(
            "SELECT greatest(CAST(2 AS BIGNUM),2.5), least(2.5,CAST(2 AS UHUGEINT))",
            [[expected, smaller]]);
    }

    /// <summary>Reports values outside the supported decimal precision.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DecimalOverflow() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT greatest(CAST('340282366920938463463374607431768211455' AS UHUGEINT),0.5)",
            CancellationToken.None).SingleAsync()).Throws<OverflowException>();
}
