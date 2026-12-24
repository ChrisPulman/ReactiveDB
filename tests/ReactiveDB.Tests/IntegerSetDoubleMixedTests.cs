// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks mixed integer, text and double composite set keys.</summary>
public sealed class IntegerSetDoubleMixedTests
{
    /// <summary>Width of an inline pair key.</summary>
    private const int PairWidth = 2;

    /// <summary>Width of a mixed key using the wide index.</summary>
    private const int WideWidth = 4;

    /// <summary>First key position.</summary>
    private const int FirstPosition = 0;

    /// <summary>Second key position.</summary>
    private const int SecondPosition = 1;

    /// <summary>Integer position in the wide key.</summary>
    private const int IntegerPosition = 2;

    /// <summary>Second double position in the wide key.</summary>
    private const int SecondDoublePosition = 3;

    /// <summary>Initial integer key value.</summary>
    private const long IntegerValue = 42;

    /// <summary>Different integer key value.</summary>
    private const long OtherIntegerValue = 43;

    /// <summary>Nonzero payload ignored for an invalid lane.</summary>
    private const long NullPayload = 123;

    /// <summary>First NaN representation.</summary>
    private const long PositiveNaNBits = 0x7ff8000000000001;

    /// <summary>Different NaN representation.</summary>
    private const long OtherNaNBits = 0x7ff8000000000002;

    /// <summary>Double that rounds to the smallest positive decimal in the decimal grouping domain.</summary>
    private const double DecimalPeer = 1.0000000000000001E-28;

    /// <summary>Decimal-domain peer of the nearby double.</summary>
    private const double Quantum = 1E-28;

    /// <summary>Different double key value.</summary>
    private const double OtherValue = 2.0;

    /// <summary>Initial text key value.</summary>
    private const string Text = "alpha";

    /// <summary>Different text key value.</summary>
    private const string OtherText = "beta";

    /// <summary>Normalizes floating peers in an inline pair while keeping the text position distinct.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Accept_DoubleAndTextPair_NormalizesDoublePeers()
    {
        var lanes = new SqlIntegerSetLanes(PairWidth);
        lanes.SetDouble(FirstPosition, true, BitConverter.DoubleToInt64Bits(DecimalPeer));
        lanes.SetText(SecondPosition, Text);
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(FirstPosition, true, BitConverter.DoubleToInt64Bits(Quantum));
        lanes.SetText(SecondPosition, Text);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetText(SecondPosition, OtherText);
        await Assert.That(lanes.Accept()).IsTrue();
    }

    /// <summary>Normalizes each double independently without merging different integer or text values.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Accept_MixedWideKey_KeepsDoublePositionsIndependent()
    {
        var lanes = new SqlIntegerSetLanes(WideWidth);
        lanes.SetText(FirstPosition, Text);
        lanes.SetDouble(SecondPosition, true, 0);
        lanes.Key[IntegerPosition] = (true, IntegerValue);
        lanes.SetDouble(SecondDoublePosition, true, BitConverter.DoubleToInt64Bits(DecimalPeer));
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(SecondPosition, true, long.MinValue);
        lanes.SetDouble(SecondDoublePosition, true, BitConverter.DoubleToInt64Bits(Quantum));
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetDouble(SecondPosition, true, BitConverter.DoubleToInt64Bits(OtherValue));
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(SecondPosition, true, 0);
        lanes.SetDouble(SecondDoublePosition, true, BitConverter.DoubleToInt64Bits(OtherValue));
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(SecondDoublePosition, true, BitConverter.DoubleToInt64Bits(Quantum));
        lanes.Key[IntegerPosition] = (true, OtherIntegerValue);
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.Key[IntegerPosition] = (true, IntegerValue);
        lanes.SetText(FirstPosition, OtherText);
        await Assert.That(lanes.Accept()).IsTrue();
    }

    /// <summary>Normalizes NaN payloads and null payloads separately in a mixed key.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Accept_MixedWideKey_NormalizesNaNsAndNullPayloads()
    {
        var lanes = new SqlIntegerSetLanes(WideWidth);
        lanes.SetText(FirstPosition, Text);
        lanes.SetDouble(SecondPosition, true, PositiveNaNBits);
        lanes.Key[IntegerPosition] = (false, NullPayload);
        lanes.SetDouble(SecondDoublePosition, false, NullPayload);
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(SecondPosition, true, OtherNaNBits);
        lanes.Key[IntegerPosition] = (false, 0);
        lanes.SetDouble(SecondDoublePosition, false, 0);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetDouble(SecondPosition, false, NullPayload);
        lanes.SetDouble(SecondDoublePosition, true, PositiveNaNBits);
        await Assert.That(lanes.Accept()).IsTrue();

        lanes.SetDouble(SecondPosition, false, 0);
        lanes.SetDouble(SecondDoublePosition, true, OtherNaNBits);
        await Assert.That(lanes.Accept()).IsFalse();

        lanes.SetText(FirstPosition, null);
        await Assert.That(lanes.Accept()).IsTrue();
    }
}
