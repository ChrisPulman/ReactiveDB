// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Exercises wide integral inputs in list bit aggregates.</summary>
public sealed class WideBitListTests
{
    /// <summary>Maximum unsigned 128-bit integer.</summary>
    private const string UnsignedMaximum = "340282366920938463463374607431768211455";

    /// <summary>Integer immediately below the unsigned 128-bit maximum.</summary>
    private const string UnsignedPrevious = "340282366920938463463374607431768211454";

    /// <summary>Integer two below the unsigned 128-bit maximum.</summary>
    private const string UnsignedLower = "340282366920938463463374607431768211453";

    /// <summary>First integer beyond the unsigned 128-bit range.</summary>
    private const string BeyondUnsigned = "340282366920938463463374607431768211456";

    /// <summary>Integer two beyond the unsigned 128-bit range.</summary>
    private const string BeyondUnsignedTwo = "340282366920938463463374607431768211458";

    /// <summary>Reduces unsigned values at the maximum without losing high bits and ignores nulls.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task UnsignedReductionsPreserveHighBits()
    {
        const string items = $"['{UnsignedMaximum}'::UHUGEINT, NULL, '{UnsignedPrevious}'::UHUGEINT]";
        const string sql = $"SELECT list_aggregate({items}, 'bit_and'), list_aggregate({items}, 'bit_or'), list_aggregate({items}, 'bit_xor')";
        await GroupingAssertions.CheckAsync(sql, [[UInt128.MaxValue - UInt128.One, UInt128.MaxValue, UInt128.One]]);
    }

    /// <summary>Applies signed arbitrary-precision bitwise operations and ignores nulls.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BigIntegerReductionsPreserveSignAndHighBits()
    {
        const string items = $"['-1'::BIGNUM, NULL, '{BeyondUnsigned}'::BIGNUM]";
        const string sql = $"SELECT list_aggregate({items}, 'bit_and'), list_aggregate({items}, 'bit_or'), list_aggregate({items}, 'bit_xor')";
        var highBit = BigInteger.One << 128;
        await GroupingAssertions.CheckAsync(sql, [[highBit, BigInteger.MinusOne, -highBit - BigInteger.One]]);
    }

    /// <summary>Returns null for empty, null and all-null list reductions.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullListsReturnNull()
    {
        const string sql = "SELECT list_aggregate([], 'bit_and'), list_aggregate(NULL, 'bit_or'), "
            + "list_aggregate([NULL], 'bit_xor'), list_aggregate([NULL], 'bitstring_agg')";
        await GroupingAssertions.CheckAsync(sql, [[null, null, null, null]]);
    }

    /// <summary>Builds inferred and explicit short bit strings at wide positions.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task BitStringsUseWidePositionsAndBounds()
    {
        const string sql = $"SELECT list_aggregate(['{UnsignedLower}'::UHUGEINT, NULL, '{UnsignedMaximum}'::UHUGEINT], 'bitstring_agg'), "
            + $"list_aggregate(['{UnsignedPrevious}'::UHUGEINT], 'bitstring_agg', '{UnsignedLower}'::UHUGEINT, '{UnsignedMaximum}'::UHUGEINT), "
            + $"list_aggregate(['{BeyondUnsigned}'::BIGNUM, NULL, '{BeyondUnsignedTwo}'::BIGNUM], 'bitstring_agg'), "
            + $"list_aggregate(['{BeyondUnsignedTwo}'::BIGNUM], 'bitstring_agg', '{BeyondUnsigned}'::BIGNUM, '{BeyondUnsignedTwo}'::BIGNUM)";
        await GroupingAssertions.CheckAsync(sql, [[BitString.Parse("101"), BitString.Parse("010"), BitString.Parse("101"), BitString.Parse("001")]]);
    }
}
