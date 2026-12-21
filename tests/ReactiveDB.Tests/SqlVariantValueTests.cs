// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Exercises immutable variant values and their type descriptions.</summary>
public sealed class SqlVariantValueTests
{
    /// <summary>Maximum supported container nesting.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Copies nested mutable inputs and exposes sorted read-only containers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FreezesNestedValues()
    {
        const int originalItem = 7;
        const int replacementItem = 99;
        const byte replacementByte = 9;
        var bytes = new byte[] { 1, 2 };
        var items = new List<object?> { originalItem, null, bytes };
        var input = new Dictionary<string, object?> { ["z"] = items, ["A"] = true, ["a"] = "text" };
        var variant = Variant.Create(input);
        items[0] = replacementItem;
        bytes[0] = replacementByte;
        input.Clear();

        var fields = (IReadOnlyDictionary<string, object?>)variant.Value!;
        var frozen = (IReadOnlyList<object?>)fields["z"]!;
        await Assert.That(variant.Type).IsEqualTo("OBJECT");
        await Assert.That(string.Join(",", fields.Keys)).IsEqualTo("A,a,z");
        await Assert.That(frozen[0]).IsEqualTo(originalItem);
        await Assert.That(frozen[1]).IsNull();
        await Assert.That(((Blob)frozen[2]!).Bytes[0]).IsEqualTo((byte)1);
        await Assert.That(() => ((IDictionary<string, object?>)fields)["new"] = 1).Throws<NotSupportedException>();
        await Assert.That(() => ((IList<object?>)frozen)[0] = 1).Throws<NotSupportedException>();
    }

    /// <summary>Classifies each supported scalar without changing its value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScalarCategories()
    {
        const decimal scaledDecimal = 1.20M;
        (object? Value, string Type)[] cases =
        [
            (null, "VARIANT_NULL"), (true, "BOOLEAN"), ((sbyte)1, "INT8"), ((short)1, "INT16"),
            (1, "INT32"), (1L, "INT64"), ((Int128)1, "INT128"), ((byte)1, "UINT8"),
            ((ushort)1, "UINT16"), (1U, "UINT32"), (1UL, "UINT64"), ((UInt128)1, "UINT128"),
            (BigInteger.One, "BIGNUM"), (1F, "FLOAT"), (1D, "DOUBLE"), (scaledDecimal, "DECIMAL"),
            (ExactDecimal.Parse("0.001"), "DECIMAL"), ("text", "VARCHAR"),
            (DateOnly.FromDateTime(DateTime.UnixEpoch), "DATE"), (TimeOnly.MinValue, "TIME"),
            (DateTime.UnixEpoch, "TIMESTAMP"), (DateTimeOffset.UnixEpoch, "TIMESTAMPTZ"),
            (TimeSpan.FromSeconds(1), "INTERVAL"), (Guid.Empty, "UUID"),
        ];
        foreach (var (value, type) in cases)
        {
            var variant = Variant.Create(value);
            await Assert.That(variant.Type).IsEqualTo(type);
            await Assert.That(variant.Value).IsEqualTo(value);
        }

        await Assert.That(Variant.Create(null).ToString()).IsEqualTo("null");
        await Assert.That(Variant.Create("text").ToString()).IsEqualTo("text");
        await Assert.That(Variant.Create(Array.Empty<byte>()).Type).IsEqualTo("BLOB");
    }

    /// <summary>Rejects unsupported leaves, keys, cycles and excessive nesting.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidValues()
    {
        var invalidKeys = new Hashtable { [1] = "value" };
        var cycle = new List<object?>();
        cycle.Add(cycle);
        object? nested = null;
        for (var i = 0; i < MaximumDepth; i++)
        {
            nested = new object?[] { nested };
        }

        await Assert.That(Variant.Create(nested).Type).IsEqualTo("ARRAY");
        var excessive = new object?[] { nested };
        await Assert.That(() => Variant.Create(excessive)).Throws<FormatException>();
        await Assert.That(() => Variant.Create(cycle)).Throws<FormatException>();
        await Assert.That(() => Variant.Create(invalidKeys)).Throws<FormatException>();
        await Assert.That(static () => Variant.Create(new())).Throws<FormatException>();
        const int radix = 10;
        await Assert.That(static () => Variant.Create(BigInteger.Pow(radix, SqlBigNumber.MaximumDigits))).Throws<OverflowException>();
    }

    /// <summary>Reports immediate container shape and exact decimal precision and scale.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypeDetails()
    {
        const string sql = "SELECT variant_typeof(CAST(struct_pack(z := 1, a := 2) AS VARIANT)), "
            + "variant_typeof(CAST([1,2,3] AS VARIANT)), variant_typeof(CAST(12.50 AS VARIANT)), "
            + "variant_typeof(CAST(42 AS VARIANT))";
        await GroupingAssertions.CheckAsync(sql, [["OBJECT(a, z)", "ARRAY(3)", "DECIMAL(4, 2)", "INT32"]]);
    }
}
