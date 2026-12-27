// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dictionary value equality and its corresponding hash codes.</summary>
public sealed class ArrowDictionaryComparerTests
{
    /// <summary>A representative string value.</summary>
    private const string StringValue = "value";

    /// <summary>A half-precision quiet NaN payload.</summary>
    private const ushort HalfNanBits = 0x7e01;

    /// <summary>A different half-precision quiet NaN payload.</summary>
    private const ushort OtherHalfNanBits = 0x7e02;

    /// <summary>A single-precision quiet NaN payload.</summary>
    private const int SingleNanBits = 0x7fc00001;

    /// <summary>A different single-precision quiet NaN payload.</summary>
    private const int OtherSingleNanBits = 0x7fc00002;

    /// <summary>A double-precision quiet NaN payload.</summary>
    private const long DoubleNanBits = 0x7ff8000000000001;

    /// <summary>A different double-precision quiet NaN payload.</summary>
    private const long OtherDoubleNanBits = 0x7ff8000000000002;

    /// <summary>Nulls compare consistently and cannot be hashed.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task HandlesNulls()
    {
        var comparer = ArrowDictionaryComparer.Instance;
        await Assert.That(comparer.Equals(null, null)).IsTrue();
        await Assert.That(comparer.Equals(null, StringValue)).IsFalse();
        await Assert.That(comparer.Equals(StringValue, null)).IsFalse();
        await Assert.That(() => comparer.GetHashCode(null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Scalar types remain distinct and strings use ordinal equality.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesScalarTypesAndStrings()
    {
        var comparer = ArrowDictionaryComparer.Instance;
        await Assert.That(comparer.Equals(1, 1L)).IsFalse();
        await Assert.That(comparer.Equals(1F, 1D)).IsFalse();
        await Assert.That(comparer.Equals("Value", StringValue)).IsFalse();
        await Assert.That(comparer.Equals("\u00e9", "e\u0301")).IsFalse();
        await AssertEqualAndHash(StringValue, new string(['v', 'a', 'l', 'u', 'e']));
        await AssertEqualAndHash(1, 1);
    }

    /// <summary>Binary equality depends on contents and length rather than array identity.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesBinaryContents()
    {
        byte[] value = [1, 2, 3];
        byte[] copy = [1, 2, 3];
        byte[] changed = [1, 2, 4];
        byte[] shorter = [1, 2];
        var comparer = ArrowDictionaryComparer.Instance;
        await AssertEqualAndHash(value, copy);
        await AssertEqualAndHash(Array.Empty<byte>(), Array.Empty<byte>());
        await Assert.That(comparer.Equals(value, changed)).IsFalse();
        await Assert.That(comparer.Equals(value, shorter)).IsFalse();
        await Assert.That(comparer.Equals(value, "AQID")).IsFalse();
    }

    /// <summary>Nested values hash consistently with null elements and stay distinct from scalar values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesNestedValuesAndHashesNullElements()
    {
        const string firstField = "a";
        const string secondField = "b";
        var comparer = ArrowDictionaryComparer.Instance;
        object?[] items = [null, StringValue];
        var fields = new Dictionary<string, object?> { [firstField] = null, [secondField] = StringValue };
        KeyValuePair<object, object?>[] entries = [new(firstField, null), new(secondField, StringValue)];
        await AssertEqualAndHash(items, items.Clone());
        await AssertEqualAndHash(fields, new Dictionary<string, object?> { [secondField] = StringValue, [firstField] = null });
        await AssertEqualAndHash(entries, new KeyValuePair<object, object?>[] { new(firstField, null), new(secondField, StringValue) });
        await Assert.That(comparer.Equals(items, StringValue)).IsFalse();
        await Assert.That(comparer.Equals(fields, StringValue)).IsFalse();
        await Assert.That(comparer.Equals(entries, StringValue)).IsFalse();
    }

    /// <summary>Half-precision zero signs and NaN payloads remain distinct.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ComparesHalfBits() => AssertFloatingBits(
        Half.Zero,
        Half.NegativeZero,
        BitConverter.UInt16BitsToHalf(HalfNanBits),
        BitConverter.UInt16BitsToHalf(HalfNanBits),
        BitConverter.UInt16BitsToHalf(OtherHalfNanBits));

    /// <summary>Single-precision zero signs and NaN payloads remain distinct.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ComparesSingleBits() => AssertFloatingBits(
        0F,
        float.NegativeZero,
        BitConverter.Int32BitsToSingle(SingleNanBits),
        BitConverter.Int32BitsToSingle(SingleNanBits),
        BitConverter.Int32BitsToSingle(OtherSingleNanBits));

    /// <summary>Double-precision zero signs and NaN payloads remain distinct.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ComparesDoubleBits() => AssertFloatingBits(
        0D,
        double.NegativeZero,
        BitConverter.Int64BitsToDouble(DoubleNanBits),
        BitConverter.Int64BitsToDouble(DoubleNanBits),
        BitConverter.Int64BitsToDouble(OtherDoubleNanBits));

    /// <summary>Checks exact zero and NaN comparisons for one floating-point type.</summary>
    /// <param name="positiveZero">Positive zero.</param>
    /// <param name="negativeZero">Negative zero.</param>
    /// <param name="nan">A NaN value.</param>
    /// <param name="nanCopy">A NaN with identical bits.</param>
    /// <param name="otherNan">A NaN with a different payload.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertFloatingBits(object positiveZero, object negativeZero, object nan, object nanCopy, object otherNan)
    {
        var comparer = ArrowDictionaryComparer.Instance;
        await Assert.That(comparer.Equals(positiveZero, negativeZero)).IsFalse();
        await Assert.That(comparer.Equals(negativeZero, positiveZero)).IsFalse();
        await Assert.That(comparer.Equals(nan, otherNan)).IsFalse();
        await Assert.That(comparer.Equals(otherNan, nan)).IsFalse();
        await AssertEqualAndHash(positiveZero, positiveZero);
        await AssertEqualAndHash(negativeZero, negativeZero);
        await AssertEqualAndHash(nan, nanCopy);
    }

    /// <summary>Checks symmetric equality and equal hash codes.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Equivalent value.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertEqualAndHash(object left, object right)
    {
        var comparer = ArrowDictionaryComparer.Instance;
        await Assert.That(comparer.Equals(left, right)).IsTrue();
        await Assert.That(comparer.Equals(right, left)).IsTrue();
        await Assert.That(comparer.GetHashCode(left)).IsEqualTo(comparer.GetHashCode(right));
    }
}
