// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks floating-point hash collisions and nullable keys in inline set lanes.</summary>
public sealed class IntegerSetDoubleCollisionTests
{
    /// <summary>Number of components in a single-lane key.</summary>
    private const int SingleWidth = 1;

    /// <summary>Number of components in a paired key.</summary>
    private const int PairWidth = 2;

    /// <summary>Index of the first key component.</summary>
    private const int FirstLane = 0;

    /// <summary>Index of the second key component.</summary>
    private const int SecondLane = 1;

    /// <summary>First of two distinct values sharing a scalar hash.</summary>
    private const double FirstValue = 1D;

    /// <summary>Second of two distinct values sharing a scalar hash.</summary>
    private const double SecondValue = 2.000000953208655D;

    /// <summary>Unchanging value in a paired key.</summary>
    private const double FixedValue = 42D;

    /// <summary>First arbitrary stale bit pattern on a null lane.</summary>
    private const long FirstStaleBits = 123;

    /// <summary>Second arbitrary stale bit pattern on a null lane.</summary>
    private const long SecondStaleBits = 456;

    /// <summary>Distinct values with the same scalar hash remain separate in a single lane.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SingleLaneRetainsDistinctValuesWithMatchingHashes()
    {
        var first = BitConverter.DoubleToInt64Bits(FirstValue);
        var second = BitConverter.DoubleToInt64Bits(SecondValue);
        await Assert.That(SqlDoubleGroupKey.Hash(first)).IsEqualTo(SqlDoubleGroupKey.Hash(second));
        var lanes = new SqlIntegerSetLanes(SingleWidth);

        lanes.SetDouble(FirstLane, true, first);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetDouble(FirstLane, true, second);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetDouble(FirstLane, true, first);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetDouble(FirstLane, true, second);
        await Assert.That(lanes.Accept()).IsFalse();
    }

    /// <summary>Colliding values remain separate when either component of a pair changes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PairLanesRetainDistinctValuesWithMatchingHashes()
    {
        var first = BitConverter.DoubleToInt64Bits(FirstValue);
        var second = BitConverter.DoubleToInt64Bits(SecondValue);
        var fixedBits = BitConverter.DoubleToInt64Bits(FixedValue);
        await Assert.That(SqlDoubleGroupKey.Hash(first)).IsEqualTo(SqlDoubleGroupKey.Hash(second));
        var lanes = new SqlIntegerSetLanes(PairWidth);

        lanes.SetDouble(FirstLane, true, first);
        lanes.SetDouble(SecondLane, true, fixedBits);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetDouble(FirstLane, true, second);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetDouble(FirstLane, true, fixedBits);
        lanes.SetDouble(SecondLane, true, first);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetDouble(SecondLane, true, second);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetDouble(FirstLane, true, first);
        lanes.SetDouble(SecondLane, true, fixedBits);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetDouble(FirstLane, true, fixedBits);
        lanes.SetDouble(SecondLane, true, second);
        await Assert.That(lanes.Accept()).IsFalse();
    }

    /// <summary>Stale bits on null lanes do not distinguish nulls or collapse them into valid zero.</summary>
    /// <param name="width">Number of lanes in the key.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SingleWidth)]
    [Arguments(PairWidth)]
    public async Task NullWithStaleBitsIsDistinctFromValidZero(int width)
    {
        var lanes = new SqlIntegerSetLanes(width);
        if (width == PairWidth)
        {
            lanes.SetDouble(SecondLane, true, BitConverter.DoubleToInt64Bits(FixedValue));
        }

        lanes.SetDouble(FirstLane, false, FirstStaleBits);
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetDouble(FirstLane, true, BitConverter.DoubleToInt64Bits(0D));
        await Assert.That(lanes.Accept()).IsTrue();
        lanes.SetDouble(FirstLane, false, SecondStaleBits);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetDouble(FirstLane, true, BitConverter.DoubleToInt64Bits(0D));
        await Assert.That(lanes.Accept()).IsFalse();
    }
}
