// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks structural variant ordering and its compatible hashes.</summary>
public sealed class SqlVariantOrderTests
{
    /// <summary>Exact numeric representations compare and hash by value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactNumbersShareEqualityAndHash()
    {
        const int oneThousandCoefficient = 1000;
        const int thousandthsScale = 3;
        const decimal lowerNegative = -1.25M;
        const int higherNegativeCoefficient = -124;
        const int hundredthsScale = 2;
        const int decimalRadix = 10;
        const int wideExponent = 35;
        object[] ones = [(sbyte)1, (byte)1, (short)1, (ushort)1, 1, 1U, 1L, 1UL, (Int128)1, (UInt128)1, BigInteger.One, 1.00M, new ExactDecimal(oneThousandCoefficient, thousandthsScale)];
        foreach (var left in ones)
        {
            foreach (var right in ones)
            {
                await Assert.That(SqlVariantOrder.Compare(left, right)).IsEqualTo(0);
                await Assert.That(SqlVariantOrder.Hash(left)).IsEqualTo(SqlVariantOrder.Hash(right));
            }
        }

        await Assert.That(SqlVariantOrder.Compare(lowerNegative, new ExactDecimal(higherNegativeCoefficient, hundredthsScale))).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(new ExactDecimal(higherNegativeCoefficient, hundredthsScale), lowerNegative)).IsGreaterThan(0);
        await Assert.That(SqlVariantOrder.Compare(BigInteger.Pow(decimalRadix, wideExponent), new ExactDecimal(1, 0))).IsGreaterThan(0);
        await Assert.That(SqlVariantOrder.Compare(0, new ExactDecimal(0, thousandthsScale))).IsEqualTo(0);
        await Assert.That(SqlVariantOrder.Hash(0)).IsEqualTo(SqlVariantOrder.Hash(new ExactDecimal(0, thousandthsScale)));
    }

    /// <summary>Arrays compare lexicographically and hash equivalent children identically.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArraysCompareRecursively()
    {
        const decimal lowerItem = 2M;
        const int equalCoefficient = 200;
        const int equalScale = 2;
        const int higherItem = 3;
        object?[] lower = [1, new object?[] { null, lowerItem }];
        object?[] equal = [1L, new object?[] { null, new ExactDecimal(equalCoefficient, equalScale) }];
        object?[] higher = [1, new object?[] { null, higherItem }];
        object?[] prefix = [1];
        await Assert.That(SqlVariantOrder.Compare(lower, equal)).IsEqualTo(0);
        await Assert.That(SqlVariantOrder.Hash(lower)).IsEqualTo(SqlVariantOrder.Hash(equal));
        await Assert.That(SqlVariantOrder.Compare(lower, higher)).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(higher, lower)).IsGreaterThan(0);
        await Assert.That(SqlVariantOrder.Compare(prefix, lower)).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(lower, prefix)).IsGreaterThan(0);
        await Assert.That(SqlVariantOrder.Compare(Array.Empty<object?>(), Array.Empty<object?>())).IsEqualTo(0);
    }

    /// <summary>Frozen objects compare sorted ordinal keys and nested values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ObjectsCompareBySortedKeysAndValues()
    {
        const decimal decimalValue = 2M;
        const long equivalentValue = 2L;
        const int higherValue = 3;
        const int integerValue = 2;
        var left = Variant.Create(new Dictionary<string, object?> { ["z"] = new object?[] { 1, null }, ["a"] = decimalValue }).Value;
        var equal = Variant.Create(new Dictionary<string, object?> { ["a"] = equivalentValue, ["z"] = new object?[] { 1.0M, null } }).Value;
        var greaterValue = Variant.Create(new Dictionary<string, object?> { ["a"] = higherValue, ["z"] = new object?[] { 1, null } }).Value;
        var greaterKey = Variant.Create(new Dictionary<string, object?> { ["b"] = integerValue }).Value;
        var prefix = Variant.Create(new Dictionary<string, object?> { ["a"] = integerValue }).Value;
        await Assert.That(SqlVariantOrder.Compare(left, equal)).IsEqualTo(0);
        await Assert.That(SqlVariantOrder.Hash(left)).IsEqualTo(SqlVariantOrder.Hash(equal));
        await Assert.That(SqlVariantOrder.Compare(left, greaterValue)).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(left, greaterKey)).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(prefix, left)).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(left, prefix)).IsGreaterThan(0);
        var uppercase = Variant.Create(new Dictionary<string, object?> { ["A"] = 1 }).Value;
        var lowercase = Variant.Create(new Dictionary<string, object?> { ["a"] = 1 }).Value;
        await Assert.That(SqlVariantOrder.Compare(uppercase, lowercase)).IsLessThan(0);
    }

    /// <summary>Scalar values have deterministic domain and content ordering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarDomainsAndContent()
    {
        const byte lowerByte = 2;
        const byte higherByte = 3;
        await Assert.That(SqlVariantOrder.Compare(null, null)).IsEqualTo(0);
        HashCode nullHash = default;
        nullHash.Add("VARIANT_NULL", StringComparer.Ordinal);
        nullHash.Add<object?>(null);
        await Assert.That(SqlVariantOrder.Domain(null)).IsEqualTo("VARIANT_NULL");
        await Assert.That(SqlVariantOrder.Hash(null)).IsEqualTo(nullHash.ToHashCode());
        await Assert.That(SqlVariantOrder.Compare(1, 1F)).IsNotEqualTo(0);
        await Assert.That(SqlVariantOrder.Compare(1F, 1D)).IsEqualTo(0);
        await Assert.That(SqlVariantOrder.Hash(1F)).IsEqualTo(SqlVariantOrder.Hash(1D));
        await Assert.That(SqlVariantOrder.Compare("A", "a")).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(false, true)).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(new Blob([1, lowerByte]), new Blob([1, higherByte]))).IsLessThan(0);
        await Assert.That(SqlVariantOrder.Compare(BitString.Parse("01"), BitString.Parse("10"))).IsLessThan(0);
        var left = new Blob([1, lowerByte]);
        var right = new Blob([1, lowerByte]);
        await Assert.That(SqlVariantOrder.Compare(left, right)).IsEqualTo(0);
        await Assert.That(SqlVariantOrder.Hash(left)).IsEqualTo(SqlVariantOrder.Hash(right));
    }

    /// <summary>Checks a non-byte-aligned BIT hash against the packed representation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PackedBitHash()
    {
        const int length = 3;
        var bits = BitString.Parse("101");
        HashCode bitHash = default;
        bitHash.Add("BIT", StringComparer.Ordinal);
        bitHash.Add(BitString.FromBytes([0b1010_0000], length));
        await Assert.That(SqlVariantOrder.Domain(bits)).IsEqualTo("BIT");
        await Assert.That(SqlVariantOrder.Hash(bits)).IsEqualTo(bitHash.ToHashCode());
    }
}
