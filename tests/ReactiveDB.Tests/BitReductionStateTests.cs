// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks packed bit reduction state and its snapshots.</summary>
public sealed class BitReductionStateTests
{
    /// <summary>Nine-bit input.</summary>
    private const string Pattern = "101010101";

    /// <summary>Exclusive-or aggregate.</summary>
    private const string XorOperation = "BIT_XOR";

    /// <summary>Reduces packed values without changing earlier snapshots or inputs.</summary>
    /// <param name="operation">The aggregate operation.</param>
    /// <param name="expected">The expected reduction.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIT_AND", "100010001")]
    [Arguments("BIT_OR", "111011101")]
    [Arguments(XorOperation, "011001100")]
    public async Task PackedSnapshots(string operation, string expected)
    {
        var first = BitString.Parse(Pattern);
        var second = BitString.Parse("110011001");
        var aggregate = new SqlBitAggregate(first);
        var before = (BitString)aggregate.Result;
        var anotherBefore = (BitString)aggregate.Result;

        aggregate.Add(second, operation);
        var after = (BitString)aggregate.Result;
        aggregate.Add(second, operation);

        await Assert.That(ReferenceEquals(before, anotherBefore)).IsTrue();
        await Assert.That(ReferenceEquals(before, after)).IsFalse();
        await Assert.That(before.ToString()).IsEqualTo(Pattern);
        await Assert.That(anotherBefore.ToString()).IsEqualTo(Pattern);
        await Assert.That(after.ToString()).IsEqualTo(expected);
        await Assert.That(first.ToString()).IsEqualTo(Pattern);
        await Assert.That(second.ToString()).IsEqualTo("110011001");
        var finalExpected = operation == XorOperation ? Pattern : expected;
        await Assert.That(((BitString)aggregate.Result).ToString()).IsEqualTo(finalExpected);
    }

    /// <summary>Rejects unequal logical lengths without mutating the packed accumulator.</summary>
    /// <param name="operation">The aggregate operation.</param>
    /// <param name="first">The initial bits.</param>
    /// <param name="differentLength">The incompatible bits.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIT_AND", Pattern, "10101010")]
    [Arguments("BIT_OR", Pattern, "10101010")]
    [Arguments(XorOperation, Pattern, "10101010")]
    [Arguments("BIT_AND", "10101010", Pattern)]
    [Arguments("BIT_OR", "10101010", Pattern)]
    [Arguments(XorOperation, "10101010", Pattern)]
    public async Task DifferentLengths(string operation, string first, string differentLength)
    {
        var aggregate = new SqlBitAggregate(BitString.Parse(first));
        await Assert.That(() => aggregate.Add(BitString.Parse(differentLength), operation)).Throws<FormatException>();
        await Assert.That(((BitString)aggregate.Result).ToString()).IsEqualTo(first);
        aggregate.Add(BitString.Parse(first), operation);
        var expected = operation == XorOperation ? new string('0', first.Length) : first;
        await Assert.That(((BitString)aggregate.Result).ToString()).IsEqualTo(expected);
    }

    /// <summary>Rejects mixed integer and packed inputs in either order and preserves state.</summary>
    /// <param name="operation">The aggregate operation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BIT_AND")]
    [Arguments("BIT_OR")]
    [Arguments(XorOperation)]
    public async Task MixedKinds(string operation)
    {
        const int initial = 1;
        var bits = BitString.Parse("101");
        var packed = new SqlBitAggregate(bits);
        var numeric = new SqlBitAggregate(initial);
        await Assert.That(() => packed.Add(initial, operation)).Throws<FormatException>();
        await Assert.That(() => numeric.Add(bits, operation)).Throws<FormatException>();
        await Assert.That(packed.Result).IsEqualTo(bits);
        await Assert.That(numeric.Result).IsEqualTo(initial);
        packed.Add(bits, operation);
        numeric.Add(initial, operation);
        var expectedBits = operation == XorOperation ? "000" : "101";
        var expectedInteger = operation == XorOperation ? 0 : initial;
        await Assert.That(((BitString)packed.Result).ToString()).IsEqualTo(expectedBits);
        await Assert.That(numeric.Result).IsEqualTo(expectedInteger);
    }
}
