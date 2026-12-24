// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks floating-point set keys across the SQL numeric domains.</summary>
public sealed class IntegerSetDoubleDecimalTests
{
    /// <summary>The boundary below which nonzero floating values retain their binary identity.</summary>
    private const double DecimalThreshold = 1e-28;

    /// <summary>A representative value with runtime-dependent decimal rounding.</summary>
    private const double DecimalValue = 1.25;

    /// <summary>Checks nulls and asymmetric combinations before group keys enter the set.</summary>
    /// <returns>The test completion task.</returns>
    [Test]
    public async Task FloatingPeerComparisonPreservesNullAndDomainBoundaries()
    {
        var one = BitConverter.DoubleToInt64Bits(1D);
        var tiny = BitConverter.DoubleToInt64Bits(double.Epsilon);
        var huge = BitConverter.DoubleToInt64Bits(double.MaxValue);
        var nan = BitConverter.DoubleToInt64Bits(double.NaN);
        await Assert.That(SqlDoubleGroupKey.Equal(null, null)).IsTrue();
        await Assert.That(SqlDoubleGroupKey.Equal(null, one)).IsFalse();
        await Assert.That(SqlDoubleGroupKey.Equal(one, null)).IsFalse();
        await Assert.That(SqlDoubleGroupKey.Hash(null)).IsEqualTo(0);
        await Assert.That(SqlDoubleGroupKey.Equal(one, nan)).IsFalse();
        await Assert.That(SqlDoubleGroupKey.Equal(nan, one)).IsFalse();
        await Assert.That(SqlDoubleGroupKey.Equal(one, huge)).IsFalse();
        await Assert.That(SqlDoubleGroupKey.Equal(huge, one)).IsFalse();
        await Assert.That(SqlDoubleGroupKey.Equal(0, tiny)).IsFalse();
        await Assert.That(SqlDoubleGroupKey.Equal(tiny, 0)).IsFalse();
    }

    /// <summary>Checks that nearby values follow the scalar decimal conversion on the target runtime.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SetDouble_NearbyDecimalValues_MatchScalarConversion()
    {
        var lanes = new SqlIntegerSetLanes(1);
        var distinct = Convert.ToDecimal(double.BitIncrement(DecimalValue)) != Convert.ToDecimal(DecimalValue);
        await Assert.That(Accept(lanes, DecimalValue)).IsTrue();
        await Assert.That(Accept(lanes, double.BitIncrement(DecimalValue))).IsEqualTo(distinct);
        await Assert.That(Accept(lanes, -DecimalValue)).IsTrue();
        await Assert.That(Accept(lanes, double.BitDecrement(-DecimalValue))).IsEqualTo(distinct);
    }

    /// <summary>Checks binary identity below the decimal threshold and decimal normalization at it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SetDouble_ValuesAroundDecimalThreshold_UseExpectedDomain()
    {
        var tiny = double.BitDecrement(DecimalThreshold);
        var lanes = new SqlIntegerSetLanes(1);
        await Assert.That(Accept(lanes, tiny)).IsTrue();
        await Assert.That(Accept(lanes, double.BitDecrement(tiny))).IsTrue();
        await Assert.That(Accept(lanes, tiny)).IsFalse();
        await Assert.That(Accept(lanes, DecimalThreshold)).IsTrue();
        await Assert.That(Accept(lanes, double.BitIncrement(DecimalThreshold))).IsFalse();
        await Assert.That(Accept(lanes, -tiny)).IsTrue();
        await Assert.That(Accept(lanes, double.BitIncrement(-tiny))).IsTrue();
    }

    /// <summary>Checks distinct binary values immediately outside the decimal conversion bounds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SetDouble_DecimalRangeEdges_PreserveDistinctValues()
    {
        const double upper = (double)decimal.MaxValue;
        const double lower = (double)decimal.MinValue;
        var lanes = new SqlIntegerSetLanes(1);
        await Assert.That(Accept(lanes, double.BitDecrement(upper))).IsTrue();
        await Assert.That(Accept(lanes, upper)).IsTrue();
        await Assert.That(Accept(lanes, double.BitIncrement(upper))).IsTrue();
        await Assert.That(Accept(lanes, upper)).IsFalse();
        await Assert.That(Accept(lanes, double.BitIncrement(lower))).IsTrue();
        await Assert.That(Accept(lanes, lower)).IsTrue();
        await Assert.That(Accept(lanes, double.BitDecrement(lower))).IsTrue();
        await Assert.That(Accept(lanes, lower)).IsFalse();
    }

    /// <summary>Checks distinct values on both sides of the signed 128-bit conversion bounds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SetDouble_Int128RangeEdges_PreserveDistinctValues()
    {
        var upper = (double)Int128.MaxValue;
        var lower = (double)Int128.MinValue;
        var lanes = new SqlIntegerSetLanes(1);
        await Assert.That(Accept(lanes, double.BitDecrement(upper))).IsTrue();
        await Assert.That(Accept(lanes, upper)).IsTrue();
        await Assert.That(Accept(lanes, double.BitIncrement(upper))).IsTrue();
        await Assert.That(Accept(lanes, upper)).IsFalse();
        await Assert.That(Accept(lanes, double.BitIncrement(lower))).IsTrue();
        await Assert.That(Accept(lanes, lower)).IsTrue();
        await Assert.That(Accept(lanes, double.BitDecrement(lower))).IsTrue();
        await Assert.That(Accept(lanes, lower)).IsFalse();
    }

    /// <summary>Records one valid floating key in the reusable lane.</summary>
    /// <param name="lanes">Set being probed.</param>
    /// <param name="value">Floating value to record.</param>
    /// <returns>Whether the key was new.</returns>
    private static bool Accept(SqlIntegerSetLanes lanes, double value)
    {
        lanes.SetDouble(0, true, BitConverter.DoubleToInt64Bits(value));
        return lanes.Accept();
    }
}
