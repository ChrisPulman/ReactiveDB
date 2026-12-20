// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises exact histogram boundaries for extended integer domains.</summary>
public sealed class SqlExtendedEquiBinsTests
{
    /// <summary>Preserves endpoints beyond signed 128-bit precision.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExactBoundaries() => GroupingAssertions.CheckAsync(
        "SELECT equi_width_bins('340282366920938463463374607431768211450'::BIGNUM,'340282366920938463463374607431768211454'::BIGNUM,2::BIGNUM)="
        + "['340282366920938463463374607431768211452'::BIGNUM,'340282366920938463463374607431768211454'::BIGNUM], "
        + "equi_width_bins(0::UHUGEINT,10::UHUGEINT,2::UHUGEINT)=[5,10], equi_width_bins(0::BIGNUM,101::BIGNUM,5,true)=[20,40,60,80,100,120]",
        [[true, true, true]]);

    /// <summary>Rejects oversized extended counts before allocation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidCount()
    {
        await Assert.That(static () => SqlEquiBigInteger.Create(1, 0, 1, false)).Throws<FormatException>();
        var db = new Database();
        await Assert.That(async () => await db.Current.QuerySql(
            "SELECT equi_width_bins(0,1,'340282366920938463463374607431768211455'::UHUGEINT)",
            CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Compares extended interpolation against the fixed-width implementation.</summary>
    /// <param name="minimum">Lower bound.</param>
    /// <param name="maximum">Upper bound.</param>
    /// <param name="count">Requested bin count.</param>
    /// <param name="nice">Round endpoints.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 1, 1000, true)]
    [Arguments(0, 11, 1, true)]
    [Arguments(0, 10, 3, true)]
    [Arguments(0, 11, 10, true)]
    [Arguments(-12, -1, 5, true)]
    [Arguments(0, 101, 5, true)]
    [Arguments(1, 1, 3, false)]
    [Arguments(-13, 17, 4, false)]
    [Arguments(-1, 4, 4, true)]
    public async Task MatchesIntegralBins(long minimum, long maximum, int count, bool nice)
    {
        var expected = SqlEquiInteger.Create(minimum, maximum, count, nice);
        var actual = SqlEquiBigInteger.Create(minimum, maximum, count, nice);
        await Assert.That(actual.Count).IsEqualTo(expected.Count);
        for (var index = 0; index < actual.Count; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(new System.Numerics.BigInteger((long)expected[index]!));
        }
    }
}
