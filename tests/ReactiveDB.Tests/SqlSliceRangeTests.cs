// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks slice normalization against explicit inclusive SQL index traversal.</summary>
public sealed class SqlSliceRangeTests
{
    /// <summary>Largest exhaustive source length.</summary>
    private const int MaximumLength = 9;

    /// <summary>Largest small signed endpoint.</summary>
    private const int EndpointRadius = 12;

    /// <summary>Moderate stride exceeding several source lengths.</summary>
    private const long WideStride = 7;

    /// <summary>Pair stride.</summary>
    private const long PairStride = 2;

    /// <summary>Compares clipped ranges, omitted endpoints, and integer extremes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DifferentialRanges()
    {
        var endpoints = new List<long?> { null, long.MinValue, long.MaxValue };
        for (var value = -EndpointRadius; value <= EndpointRadius; value++)
        {
            endpoints.Add(value);
        }

        long[] steps = [long.MinValue, -WideStride, -PairStride, -1, 1, PairStride, WideStride, long.MaxValue];
        for (var length = 0; length <= MaximumLength; length++)
        {
            foreach (var begin in endpoints)
            {
                foreach (var end in endpoints)
                {
                    foreach (var step in steps)
                    {
                        await Check(length, begin, end, step);
                    }
                }
            }
        }
    }

    /// <summary>Rejects zero strides even for an empty source.</summary>
    /// <param name="length">Source length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(MaximumLength)]
    public async Task ZeroStep(int length) =>
        await Assert.That(() => SqlSliceRange.Create(length, null, null, 0)).Throws<FormatException>();

    /// <summary>Compares one normalized range with explicit source positions.</summary>
    /// <param name="length">Source length.</param>
    /// <param name="begin">Optional start.</param>
    /// <param name="end">Optional end.</param>
    /// <param name="step">Signed stride.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task Check(int length, long? begin, long? end, long step)
    {
        var expected = Reference(length, begin, end, step);
        var actual = SqlSliceRange.Create(length, begin, end, step);
        await Assert.That(actual.Count).IsEqualTo(expected.Count);
        await Assert.That(actual.Step).IsEqualTo(step);
        for (var offset = 0; offset < expected.Count; offset++)
        {
            var position = (Int128)actual.Start + ((Int128)offset * actual.Step);
            await Assert.That(position).IsEqualTo((Int128)expected[offset]);
        }
    }

    /// <summary>Traverses valid one-based positions using widened arithmetic.</summary>
    /// <param name="length">Source length.</param>
    /// <param name="begin">Optional inclusive start.</param>
    /// <param name="end">Optional inclusive end.</param>
    /// <param name="step">Nonzero signed stride.</param>
    /// <returns>Expected zero-based positions.</returns>
    private static List<int> Reference(int length, long? begin, long? end, long step)
    {
        var start = Endpoint(begin, length, step > 0 ? 1 : length);
        var stop = Endpoint(end, length, step > 0 ? length : 1);
        if (step > 0)
        {
            start = Int128.Max(1, start);
            stop = Int128.Min(length, stop);
        }
        else
        {
            start = Int128.Min(length, start);
            stop = Int128.Max(1, stop);
        }

        var result = new List<int>();
        for (var index = start; index >= 1 && index <= length && (step > 0 ? index <= stop : index >= stop); index += step)
        {
            result.Add((int)index - 1);
        }

        return result;
    }

    /// <summary>Resolves negative endpoints relative to the final element.</summary>
    /// <param name="value">Optional SQL endpoint.</param>
    /// <param name="length">Source length.</param>
    /// <param name="fallback">Direction-specific omitted default.</param>
    /// <returns>Resolved one-based endpoint.</returns>
    private static Int128 Endpoint(long? value, int length, int fallback)
    {
        if (value is not { } index)
        {
            return fallback;
        }

        return index < 0 ? (Int128)length + index + 1 : index;
    }
}
