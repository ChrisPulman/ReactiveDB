// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks floating-point composite keys across packed validity words.</summary>
public sealed class IntegerSetDoubleWideTests
{
    /// <summary>Number of lanes required to span two validity words.</summary>
    private const int Width = 65;

    /// <summary>Last lane in the first validity word.</summary>
    private const int FirstLane = 63;

    /// <summary>First lane in the second validity word.</summary>
    private const int SecondLane = 64;

    /// <summary>Adjacent floating-point values in either word are different composite keys.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task AdjacentValuesAcrossValidityWordsStayDistinct()
    {
        var lanes = new SqlIntegerSetLanes(Width);
        const double FirstValue = 1E-28;
        const double SecondValue = 2E-28;
        lanes.SetDouble(FirstLane, true, BitConverter.DoubleToInt64Bits(FirstValue));
        lanes.SetDouble(SecondLane, true, BitConverter.DoubleToInt64Bits(SecondValue));
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(FirstLane, true, BitConverter.DoubleToInt64Bits(double.BitIncrement(FirstValue)));
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(FirstLane, true, BitConverter.DoubleToInt64Bits(FirstValue));
        lanes.SetDouble(SecondLane, true, BitConverter.DoubleToInt64Bits(double.BitIncrement(SecondValue)));
        await Assert.That(lanes.Accept()).IsTrue();
    }

    /// <summary>Null and zero remain distinct in each validity word despite identical payload bits.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task NullAndZeroRemainDistinctAcrossValidityWords()
    {
        var lanes = new SqlIntegerSetLanes(Width);
        const long NullPayload = 42;
        const long ZeroBits = 0;
        lanes.SetDouble(FirstLane, false, NullPayload);
        lanes.SetDouble(SecondLane, true, ZeroBits);
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(FirstLane, true, ZeroBits);
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(FirstLane, false, ZeroBits);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetDouble(FirstLane, true, ZeroBits);
        lanes.SetDouble(SecondLane, false, NullPayload);
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(SecondLane, false, ZeroBits);
        await Assert.That(lanes.Accept()).IsFalse();
        lanes.SetDouble(SecondLane, true, ZeroBits);
        await Assert.That(lanes.Accept()).IsFalse();
    }

    /// <summary>Swapping values across the validity boundary produces a different ordered key.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task ReversedFloatingValuesAreDistinct()
    {
        var lanes = new SqlIntegerSetLanes(Width);
        const double FirstValue = 1E-28;
        const double SecondValue = 2E-28;
        var firstBits = BitConverter.DoubleToInt64Bits(FirstValue);
        var secondBits = BitConverter.DoubleToInt64Bits(SecondValue);
        lanes.SetDouble(FirstLane, true, firstBits);
        lanes.SetDouble(SecondLane, true, secondBits);
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(FirstLane, true, secondBits);
        lanes.SetDouble(SecondLane, true, firstBits);
        await Assert.That(lanes.Accept()).IsTrue();
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetDouble(FirstLane, true, firstBits);
        lanes.SetDouble(SecondLane, true, secondBits);
        await Assert.That(lanes.Accept()).IsFalse();
    }
}
