// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks floating-point pair keys as their set grows.</summary>
public sealed class IntegerSetDoubleGrowthTests
{
    /// <summary>Number of lanes in each key.</summary>
    private const int PairWidth = 2;

    /// <summary>Index of the first lane.</summary>
    private const int FirstLane = 0;

    /// <summary>Index of the second lane.</summary>
    private const int SecondLane = 1;

    /// <summary>Number of distinct nonzero keys to insert.</summary>
    private const int PairCount = 4096;

    /// <summary>Interval between null second lanes.</summary>
    private const int NullStride = 5;

    /// <summary>Ignored null payload during insertion.</summary>
    private const long NullBits = 123;

    /// <summary>Different ignored null payload during replay.</summary>
    private const long ReplayNullBits = 456;

    /// <summary>IEEE 754 positive-zero bit pattern.</summary>
    private const long PositiveZeroBits = 0;

    /// <summary>IEEE 754 negative-zero bit pattern.</summary>
    private const long NegativeZeroBits = long.MinValue;

    /// <summary>Checks that inserted pairs remain duplicates after repeated growth and reverse replay.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task FloatingPairsSurviveGrowthAndReverseReplay()
    {
        var set = new SqlIntegerSetLanes(PairWidth);
        await Assert.That(AcceptPair(set, true, PositiveZeroBits, true, NegativeZeroBits)).IsTrue();
        await Assert.That(AcceptPair(set, true, NegativeZeroBits, true, PositiveZeroBits)).IsFalse();

        var inserted = 0;
        for (var i = 0; i < PairCount; i++)
        {
            var first = BitConverter.DoubleToInt64Bits(i + 1D);
            var secondIsValid = i % NullStride != 0;
            var second = secondIsValid ? BitConverter.DoubleToInt64Bits(-i - 1D) : NullBits;
            if (AcceptPair(set, true, first, secondIsValid, second))
            {
                inserted++;
            }
        }

        var duplicates = 0;
        for (var i = PairCount - 1; i >= 0; i--)
        {
            var first = BitConverter.DoubleToInt64Bits(i + 1D);
            var secondIsValid = i % NullStride != 0;
            var second = secondIsValid ? BitConverter.DoubleToInt64Bits(-i - 1D) : ReplayNullBits;
            if (!AcceptPair(set, true, first, secondIsValid, second))
            {
                duplicates++;
            }
        }

        await Assert.That(inserted).IsEqualTo(PairCount);
        await Assert.That(duplicates).IsEqualTo(PairCount);
        await Assert.That(AcceptPair(set, true, PositiveZeroBits, true, PositiveZeroBits)).IsFalse();
        await Assert.That(AcceptPair(set, true, NegativeZeroBits, true, NegativeZeroBits)).IsFalse();
    }

    /// <summary>Writes both floating lanes and probes the set.</summary>
    /// <param name="set">Set to probe.</param>
    /// <param name="firstValid">Whether the first lane is non-null.</param>
    /// <param name="firstBits">Bits for the first lane.</param>
    /// <param name="secondValid">Whether the second lane is non-null.</param>
    /// <param name="secondBits">Bits for the second lane.</param>
    /// <returns>Whether the pair was newly inserted.</returns>
    private static bool AcceptPair(SqlIntegerSetLanes set, bool firstValid, long firstBits, bool secondValid, long secondBits)
    {
        set.SetDouble(FirstLane, firstValid, firstBits);
        set.SetDouble(SecondLane, secondValid, secondBits);
        return set.Accept();
    }
}
