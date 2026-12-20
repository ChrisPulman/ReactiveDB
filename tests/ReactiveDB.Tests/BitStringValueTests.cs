// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the immutable packed bit value contract.</summary>
public sealed class BitStringValueTests
{
    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The leading packed bit.</summary>
    private const byte LeadingBit = 128;

    /// <summary>Checks empty and byte boundary representations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LengthBoundaries()
    {
        foreach (var length in new[] { 0, 1, ByteBits - 1, ByteBits, ByteBits + 1 })
        {
            var digits = new string('1', length);
            var value = BitString.Parse(digits);
            await Assert.That(value.Length).IsEqualTo(length);
            await Assert.That(value.ByteCount).IsEqualTo((length + ByteBits - 1) / ByteBits);
            await Assert.That(value.ToString()).IsEqualTo(digits);
            await Assert.That(BitString.FromBytes(value.ToByteArray(), length).Equals(value)).IsTrue();
        }
    }

    /// <summary>Checks copying and MSB first indexed access.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CopiesAndIndexing()
    {
        byte[] input = [LeadingBit];
        var value = BitString.FromBytes(input, ByteBits);
        input[0] = 0;
        var output = value.ToByteArray();
        output[0] = 0;
        await Assert.That(value[0]).IsTrue();
        await Assert.That(value[1]).IsFalse();
        await Assert.That(value.ToString()).IsEqualTo("10000000");
        await Assert.That(() => value[-1]).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => value[ByteBits]).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects invalid digits, lengths, storage and padding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidRepresentations()
    {
        foreach (var text in new[] { "2", " 1", "1 ", "0b1", "１", "1\n" })
        {
            await Assert.That(static () => BitString.Parse(text)).Throws<FormatException>();
        }

        await Assert.That(static () => BitString.Parse(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => BitString.FromBytes([], -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => BitString.FromBytes([], 1)).Throws<ArgumentException>();
        await Assert.That(static () => BitString.FromBytes([0], 0)).Throws<ArgumentException>();
        await Assert.That(static () => BitString.FromBytes([0, 0], 1)).Throws<ArgumentException>();
        await Assert.That(static () => BitString.FromBytes([1], 1)).Throws<ArgumentException>();
    }

    /// <summary>Checks ordinal ordering, equality and null operators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EqualityAndOrdering()
    {
        BitString? missing = null;
        var left = BitString.Parse("1");
        var equal = BitString.Parse("1");
        var longer = BitString.Parse("10");
        await Assert.That(left.Equals(equal)).IsTrue();
        await Assert.That(left.Equals((object)equal)).IsTrue();
        await Assert.That(left.Equals((object)"1")).IsFalse();
        await Assert.That(left.Equals(missing)).IsFalse();
        await Assert.That(left.GetHashCode()).IsEqualTo(equal.GetHashCode());
        await Assert.That(left.CompareTo(equal)).IsEqualTo(0);
        await Assert.That(left.CompareTo(longer) < 0).IsTrue();
        await Assert.That(left.CompareTo(missing) > 0).IsTrue();
        await Assert.That(left == equal).IsTrue();
        await Assert.That(left != longer).IsTrue();
        await Assert.That(left < longer).IsTrue();
        await Assert.That(longer > left).IsTrue();
        await Assert.That(left <= equal).IsTrue();
        await Assert.That(left >= equal).IsTrue();
        await Assert.That(missing == null).IsTrue();
        await Assert.That(missing != left).IsTrue();
        await Assert.That(left != missing).IsTrue();
        await Assert.That(missing < left).IsTrue();
        await Assert.That(left > missing).IsTrue();
        await Assert.That(missing <= missing).IsTrue();
        await Assert.That(missing >= missing).IsTrue();
        await Assert.That(left < missing).IsFalse();
        await Assert.That(missing > left).IsFalse();
        await Assert.That(left <= missing).IsFalse();
        await Assert.That(missing >= left).IsFalse();
    }
    /// <summary>Checks operators with two independently supplied null operands.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null, null)]
    public async Task NullOperators(BitString? left, BitString? right)
    {
        await Assert.That(left == right).IsTrue();
        await Assert.That(left != right).IsFalse();
        await Assert.That(left <= right).IsTrue();
        await Assert.That(left >= right).IsTrue();
        await Assert.That(left < right).IsFalse();
        await Assert.That(left > right).IsFalse();
    }

    /// <summary>Checks the non-generic comparison contract.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ObjectComparison()
    {
        IComparable comparable = BitString.Parse("1");
        await Assert.That(comparable.CompareTo(null) > 0).IsTrue();
        await Assert.That(comparable.CompareTo(BitString.Parse("1"))).IsEqualTo(0);
        await Assert.That(comparable.CompareTo(BitString.Parse("10")) < 0).IsTrue();
        await Assert.That(() => comparable.CompareTo("1")).Throws<ArgumentException>();
    }}

