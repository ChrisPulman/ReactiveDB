// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks single-lane double distinctness around zero and null.</summary>
public sealed class IntegerSetDoubleZeroTests
{
    /// <summary>Width of a single-lane key.</summary>
    private const int SingleLaneWidth = 1;

    /// <summary>Position of the double in a single-lane key.</summary>
    private const int Lane = 0;

    /// <summary>Bits for positive zero.</summary>
    private const long PositiveZero = 0L;

    /// <summary>Bits for negative zero.</summary>
    private const long NegativeZero = long.MinValue;

    /// <summary>Bits for the smallest positive subnormal double.</summary>
    private const long PositiveSubnormal = 1L;

    /// <summary>Bits for the smallest negative subnormal double.</summary>
    private const long NegativeSubnormal = long.MinValue | PositiveSubnormal;

    /// <summary>Verifies signed zeros represent the same non-null key regardless of encounter order.</summary>
    /// <param name="negativeFirst">Whether negative zero is accepted first.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SetDouble_SignedZeros_AcceptsOnlyFirst(bool negativeFirst)
    {
        var set = new SqlIntegerSetLanes(SingleLaneWidth);
        set.SetDouble(Lane, true, negativeFirst ? NegativeZero : PositiveZero);
        await Assert.That(set.Accept()).IsTrue();
        set.SetDouble(Lane, true, negativeFirst ? PositiveZero : NegativeZero);
        await Assert.That(set.Accept()).IsFalse();
    }

    /// <summary>Verifies stale null bits collapse while null and zero remain distinct in either order.</summary>
    /// <param name="nullFirst">Whether null is accepted before the valid zero.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SetDouble_NullWithStaleBits_RemainsDistinctFromZero(bool nullFirst)
    {
        var set = new SqlIntegerSetLanes(SingleLaneWidth);
        set.SetDouble(Lane, !nullFirst, nullFirst ? NegativeSubnormal : NegativeZero);
        await Assert.That(set.Accept()).IsTrue();
        set.SetDouble(Lane, nullFirst, nullFirst ? PositiveZero : PositiveSubnormal);
        await Assert.That(set.Accept()).IsTrue();
        set.SetDouble(Lane, false, NegativeZero);
        await Assert.That(set.Accept()).IsFalse();
        set.SetDouble(Lane, false, PositiveZero);
        await Assert.That(set.Accept()).IsFalse();
        set.SetDouble(Lane, true, PositiveZero);
        await Assert.That(set.Accept()).IsFalse();
    }

    /// <summary>Verifies nonzero subnormals stay distinct from zero and their opposite sign.</summary>
    /// <param name="negative">Whether the first subnormal is negative.</param>
    /// <param name="subnormalFirst">Whether the subnormal is accepted before zero.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task SetDouble_Subnormals_RemainDistinct(bool negative, bool subnormalFirst)
    {
        var set = new SqlIntegerSetLanes(SingleLaneWidth);
        var bits = negative ? NegativeSubnormal : PositiveSubnormal;
        var oppositeBits = negative ? PositiveSubnormal : NegativeSubnormal;
        set.SetDouble(Lane, true, subnormalFirst ? bits : PositiveZero);
        await Assert.That(set.Accept()).IsTrue();
        set.SetDouble(Lane, true, subnormalFirst ? NegativeZero : bits);
        await Assert.That(set.Accept()).IsTrue();
        set.SetDouble(Lane, true, bits);
        await Assert.That(set.Accept()).IsFalse();
        set.SetDouble(Lane, true, oppositeBits);
        await Assert.That(set.Accept()).IsTrue();
        set.SetDouble(Lane, true, oppositeBits);
        await Assert.That(set.Accept()).IsFalse();
    }
}
