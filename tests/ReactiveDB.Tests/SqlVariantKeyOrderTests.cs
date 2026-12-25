// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks that encoded variant keys preserve structural ordering.</summary>
public sealed class SqlVariantKeyOrderTests
{
    /// <summary>Every pair of representative frozen values has the same key and value ordering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeysPreserveOrderingAcrossDomainsAndNestedValues()
    {
        object?[] values = [.. ScalarValues(), .. GeometryValues(), .. TemporalValues(), .. ContainerValues()];
        var frozen = new object?[values.Length];
        var keys = new Blob[values.Length];
        for (var index = 0; index < values.Length; index++)
        {
            frozen[index] = Variant.Create(values[index]).Value;
            keys[index] = SqlVariantKey.Create(frozen[index]);
        }

        for (var left = 0; left < frozen.Length; left++)
        {
            for (var right = 0; right < frozen.Length; right++)
            {
                var expected = Math.Sign(SqlVariantOrder.Compare(frozen[left], frozen[right]));
                var actual = Math.Sign(keys[left].Bytes.SequenceCompareTo(keys[right].Bytes));
                await Assert.That(actual).IsEqualTo(expected).Because($"values at indexes {left} and {right}");
            }
        }
    }

    /// <summary>Exercises signed zero, ordinates, empty values and component prefixes.</summary>
    /// <returns>Geometry comparison representatives.</returns>
    private static object[] GeometryValues()
    {
        var token = CancellationToken.None;
        return
        [
            WktGeometry.Parse("POINT EMPTY", token),
            WktGeometry.Parse("POINT (-1 2)", token),
            WktGeometry.Parse("POINT (-0 2)", token),
            WktGeometry.Parse("POINT (0 2)", token),
            WktGeometry.Parse("POINT ZM (0 2 3 4)", token),
            WktGeometry.Parse("POINT ZM (0 2 3 5)", token),
            WktGeometry.Parse("MULTIPOINT ((1 2))", token),
            WktGeometry.Parse("MULTIPOINT ((1 2), (3 4))", token),
        ];
    }

    /// <summary>Creates scalar representatives, including numeric and ordinal boundaries.</summary>
    /// <returns>Scalar values.</returns>
    private static object?[] ScalarValues()
    {
        const decimal negative = -1.25M;
        const int coefficient = 100;
        const int scale = 2;
        const int bigIntegerValue = 123_456_789;
        return
        [
            null,
            false,
            true,
            (sbyte)-1,
            0,
            1,
            1L,
            1.00M,
            new ExactDecimal(coefficient, scale),
            negative,
            new BigInteger(bigIntegerValue),
            float.NaN,
            float.NegativeInfinity,
            -1F,
            -0F,
            0F,
            1F,
            float.PositiveInfinity,
            double.NaN,
            double.NegativeInfinity,
            -1D,
            -0D,
            0D,
            1D,
            double.PositiveInfinity,
            string.Empty,
            "\0",
            "A",
            "a",
            "aa",
            "\u00ff",
            "\ud800\udc00",
            new Blob([]),
            new Blob([0]),
            new Blob([0, 1]),
            new Blob([1]),
            BitString.Parse("0"),
            BitString.Parse("01"),
            BitString.Parse("1"),
        ];
    }

    /// <summary>Creates temporal and identifier values.</summary>
    /// <returns>Temporal and identifier values.</returns>
    private static object?[] TemporalValues()
    {
        const int year = 2000;
        const int secondDay = 2;
        const int minute = 2;
        const int firstSecond = 3;
        const int secondSecond = 4;
        return
        [
            new DateOnly(year, 1, 1),
            new DateOnly(year, 1, secondDay),
            new TimeOnly(1, minute, firstSecond),
            new TimeOnly(1, minute, secondSecond),
            new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            new DateTime(year, 1, secondDay, 0, 0, 0, DateTimeKind.Utc),
            new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero),
            TimeSpan.Zero,
            TimeSpan.FromSeconds(1),
            Guid.Empty,
            new Guid("00000001-0000-0000-0000-000000000000"),
        ];
    }

    /// <summary>Creates nested arrays and objects with equal and distinct children.</summary>
    /// <returns>Container values.</returns>
    private static object?[] ContainerValues()
    {
        const decimal decimalTwo = 2M;
        const long longTwo = 2L;
        const int integerTwo = 2;
        const int integerThree = 3;
        return
        [
            Array.Empty<object?>(),
            new object?[] { null },
            new object?[] { 1 },
            new object?[] { 1L, null },
            new object?[] { 1, new object?[] { null, decimalTwo } },
            new object?[] { 1L, new object?[] { null, longTwo } },
            new object?[] { 1, new object?[] { null, integerThree } },
            new Dictionary<string, object?>(),
            new Dictionary<string, object?> { ["a"] = 1 },
            new Dictionary<string, object?> { ["a"] = 1L, ["z"] = new object?[] { null, integerTwo } },
            new Dictionary<string, object?> { ["z"] = new object?[] { null, decimalTwo }, ["a"] = 1M },
            new Dictionary<string, object?> { ["a"] = 1, ["z"] = new object?[] { null, integerThree } },
            new Dictionary<string, object?> { ["b"] = new Dictionary<string, object?> { ["a"] = false } },
        ];
    }
}
