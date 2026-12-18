// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Constructed finite vector values and cardinality checks.</summary>
public sealed class ParquetFiniteVectorRowsTests
{
    /// <summary>Two-item count.</summary>
    private const int Two = 2;

    /// <summary>Element depth.</summary>
    private const int Three = 3;

    /// <summary>Double type and five-item count.</summary>
    private const int Five = 5;

    /// <summary>Vector tag.</summary>
    private const int Vector = 20;

    /// <summary>Checks exact preservation and invalid vector values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Values()
    {
        object?[] values = [-0.0, double.Epsilon];
        var rows = Read(values, Two);
        var vector = (ImmutableArray<object?>)rows[0]["v"]!;
        await Assert.That(BitConverter.DoubleToInt64Bits((double)vector[0]!)).IsEqualTo(long.MinValue);
        await Assert.That(vector[1]).IsEqualTo(double.Epsilon);
        foreach (var value in new object?[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, float.NaN, float.PositiveInfinity, Half.NaN, Half.PositiveInfinity })
        {
            await Assert.That(() => Read([value], 1)).Throws<FormatException>();
        }

        await Assert.That(static () => Read([null], 1)).Throws<FormatException>();
        await Assert.That(static () => Read([1], Two)).Throws<FormatException>();
        await Assert.That(static () => Read([1], 0)).Throws<FormatException>();
        await Assert.That(static () => Read([1], null)).Throws<FormatException>();
        await Assert.That(Read([1, true, 1M, (Half)1, 1F], Five).Length).IsEqualTo(1);
    }

    /// <summary>Builds a canonical required vector and decoded leaf.</summary>
    /// <param name="values">Vector elements.</param>
    /// <param name="length">Declared cardinality.</param>
    /// <returns>Reconstructed rows.</returns>
    private static ImmutableArray<IReadOnlyDictionary<string, object?>> Read(object?[] values, long? length)
    {
        ParquetSchemaRow[] schema =
        [
            new("root", [], 0, null, null, 0, 1, null, null, null, null, null),
            new("v", ["v"], 1, null, null, 0, 1, null, null, null, Vector, null) { VectorLength = length },
            new("list", ["v", "list"], Two, null, null, Two, 1, null, null, null, null, null),
            new("element", ["v", "list", "element"], Three, Five, null, 1, 0, null, null, null, null, null),
        ];
        var repetition = new uint[values.Length];
        var definition = new uint[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            repetition[i] = i == 0 ? 0U : 1U;
            definition[i] = values[i] is null ? 1U : Two;
        }

        return ParquetNestedRows.Create(schema, [new(repetition, definition, values)], 1, default);
    }
}
