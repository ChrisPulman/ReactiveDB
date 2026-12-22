// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks exact wide integer position aggregation.</summary>
public sealed class WideBitPositionTests
{
    /// <summary>Checks SQL inference and explicit bounds beyond signed and unsigned 128-bit ranges.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SqlWidePositions()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT bitstring_agg(v) FROM (VALUES (CAST('340282366920938463463374607431768211456' AS BIGNUM)),"
                + "(CAST('340282366920938463463374607431768211458' AS BIGNUM))) t(v)",
            [[BitString.Parse("101")]]);
        await GroupingAssertions.CheckAsync(
            "SELECT bitstring_agg(v) FROM (VALUES (CAST('-340282366920938463463374607431768211456' AS BIGNUM)),"
                + "(CAST('-340282366920938463463374607431768211454' AS BIGNUM))) t(v)",
            [[BitString.Parse("101")]]);
        await GroupingAssertions.CheckAsync(
            "SELECT bitstring_agg(v, CAST('340282366920938463463374607431768211452' AS UHUGEINT), CAST('340282366920938463463374607431768211455' AS UHUGEINT))"
                + " FROM (VALUES (CAST('340282366920938463463374607431768211453' AS UHUGEINT)),"
                + "(CAST('340282366920938463463374607431768211455' AS UHUGEINT))) t(v)",
            [[BitString.Parse("0101")]]);
    }

    /// <summary>Checks promotion preserves observations and duplicate positions across carriers.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MixedCarriers()
    {
        const int gap = 2;
        var edge = (BigInteger)Int128.MaxValue;
        var aggregate = new SqlBitStringAggregate(null);
        aggregate.Add(Int128.MaxValue);
        aggregate.Add((UInt128)(edge + gap));
        aggregate.Add(edge);
        aggregate.Add(edge + gap);
        aggregate.Add(edge + 1);
        await Assert.That(aggregate.Result()).IsEqualTo(BitString.Parse("111"));

        var small = new SqlBitStringAggregate(SqlBitStringAggregate.Bounds(-1L, new BigInteger(gap)));
        small.Add(-1);
        small.Add((UInt128)1);
        small.Add(new BigInteger(1));
        await Assert.That(small.Result()).IsEqualTo(BitString.Parse("1010"));
    }

    /// <summary>Checks inferred and explicit ranges at large positive and negative offsets.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LargeOffsets()
    {
        const int gap = 2;
        const int upperPadding = 3;
        const int outsideUpper = 4;
        foreach (var offset in new[] { BigInteger.One << 200, -(BigInteger.One << 200) })
        {
            var inferred = new SqlBitStringAggregate(null);
            inferred.Add(offset + gap);
            inferred.Add(offset);
            inferred.Add(offset + gap);
            await Assert.That(inferred.Result()).IsEqualTo(BitString.Parse("101"));
            var bounded = new SqlBitStringAggregate(SqlBitStringAggregate.Bounds(offset - 1, offset + upperPadding));
            bounded.Add(offset);
            bounded.Add(offset + gap);
            await Assert.That(bounded.Result()).IsEqualTo(BitString.Parse("01010"));
            await Assert.That(() => bounded.Add(offset - gap)).Throws<FormatException>();
            await Assert.That(() => bounded.Add(offset + outsideUpper)).Throws<FormatException>();
        }
    }

    /// <summary>Rejects nonintegral positions and ranges whose exact span cannot be represented.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidPositionsAndSpans()
    {
        const decimal fraction = 1.5M;
        var offset = BigInteger.One << 200;
        await Assert.That(() => SqlBitStringAggregate.Bounds(offset, offset - 1)).Throws<FormatException>();
        await Assert.That(() => SqlBitStringAggregate.Bounds(offset, offset + int.MaxValue)).Throws<FormatException>();
        await Assert.That(static () => SqlBitStringAggregate.Bounds(Int128.MinValue, UInt128.MaxValue)).Throws<FormatException>();
        await Assert.That(() => SqlBitStringAggregate.Bounds(null, offset)).Throws<FormatException>();
        var aggregate = new SqlBitStringAggregate(null);
        await Assert.That(() => aggregate.Add(fraction)).Throws<FormatException>();
        await Assert.That(() => aggregate.Add("1")).Throws<FormatException>();
        await Assert.That(() => SqlBitStringAggregate.Bounds(fraction, offset)).Throws<FormatException>();
        aggregate.Add(-offset);
        await Assert.That(() => aggregate.Add(fraction)).Throws<FormatException>();
        await Assert.That(aggregate.Result()).IsEqualTo(BitString.Parse("1"));
        aggregate.Add(offset);
        await Assert.That(() => aggregate.Result()).Throws<FormatException>();
    }
}
