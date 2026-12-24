// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks distinct special double values in inline integer-set lanes.</summary>
public sealed class IntegerSetDoubleSpecialTests
{
    /// <summary>The width of a single-component key.</summary>
    private const int SingleWidth = 1;

    /// <summary>The width of a two-component key.</summary>
    private const int PairWidth = 2;

    /// <summary>The position of the double component.</summary>
    private const int DoubleLane = 0;

    /// <summary>The position of the integer component.</summary>
    private const int IntegerLane = 1;

    /// <summary>A positive quiet NaN with a nonzero payload.</summary>
    private const long PositiveNanBits = 0x7ff8000000000001L;

    /// <summary>A positive signaling NaN with a different payload.</summary>
    private const long SignalingNanBits = 0x7ff0000000000002L;

    /// <summary>A negative quiet NaN with another payload.</summary>
    private const long NegativeNanBits = unchecked((long)0xfff8000000000003UL);

    /// <summary>A first integer component used with paired keys.</summary>
    private const long FirstInteger = 11;

    /// <summary>A second integer component used with paired keys.</summary>
    private const long SecondInteger = 29;

    /// <summary>NaN payloads and signs compare equal while infinities and finite extremes remain distinct.</summary>
    /// <param name="width">The number of components in the key.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SingleWidth)]
    [Arguments(PairWidth)]
    public async Task SetDouble_SpecialValues_NormalizesNaNsAndPreservesDistinctValues(int width)
    {
        var lanes = new SqlIntegerSetLanes(width);
        if (width == PairWidth)
        {
            lanes.Key[IntegerLane] = (true, FirstInteger);
        }

        var cases = new (long Bits, bool Expected)[]
        {
            (PositiveNanBits, true),
            (SignalingNanBits, false),
            (NegativeNanBits, false),
            (BitConverter.DoubleToInt64Bits(double.PositiveInfinity), true),
            (BitConverter.DoubleToInt64Bits(double.NegativeInfinity), true),
            (BitConverter.DoubleToInt64Bits(double.MaxValue), true),
            (BitConverter.DoubleToInt64Bits(double.MinValue), true),
            (BitConverter.DoubleToInt64Bits(double.PositiveInfinity), false),
            (BitConverter.DoubleToInt64Bits(double.NegativeInfinity), false),
            (BitConverter.DoubleToInt64Bits(double.MaxValue), false),
            (BitConverter.DoubleToInt64Bits(double.MinValue), false),
        };

        foreach (var (bits, expected) in cases)
        {
            lanes.SetDouble(DoubleLane, true, bits);
            await Assert.That(lanes.Accept()).IsEqualTo(expected);
        }
    }

    /// <summary>NaN normalization preserves the integer component of a composite key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SetDouble_NanInPair_DistinguishesIntegerComponents()
    {
        var lanes = new SqlIntegerSetLanes(PairWidth);
        lanes.Key[IntegerLane] = (true, FirstInteger);
        lanes.SetDouble(DoubleLane, true, PositiveNanBits);
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.Key[IntegerLane] = (true, SecondInteger);
        lanes.SetDouble(DoubleLane, true, NegativeNanBits);
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.Key[IntegerLane] = (true, FirstInteger);
        lanes.SetDouble(DoubleLane, true, SignalingNanBits);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.Key[IntegerLane] = (true, SecondInteger);
        lanes.SetDouble(DoubleLane, true, PositiveNanBits);
        await Assert.That(lanes.Accept()).IsFalse();
    }
}
