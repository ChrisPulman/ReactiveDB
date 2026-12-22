// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks fill extrapolation at value type boundaries.</summary>
public sealed class FillBoundsTests
{
    /// <summary>Returns null outside a type's range while preserving other partition results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtrapolationOutsideValueBounds()
    {
        const int two = 2;
        const int three = 3;
        const int four = 4;
        const long tickStep = TimeSpan.TicksPerSecond;
        object?[] axis = [0, 1, two, three, four];
        (object Low, object LowMiddle, object LowHigh, object LowTail,
            object HighHead, object HighLow, object HighMiddle, object High)[] cases =
        [
            (DateOnly.MinValue, DateOnly.MinValue.AddDays(1), DateOnly.MinValue.AddDays(two), DateOnly.MinValue.AddDays(three),
                DateOnly.MaxValue.AddDays(-three), DateOnly.MaxValue.AddDays(-two), DateOnly.MaxValue.AddDays(-1), DateOnly.MaxValue),
            (DateTime.MinValue, DateTime.MinValue.AddTicks(tickStep), DateTime.MinValue.AddTicks(two * tickStep), DateTime.MinValue.AddTicks(three * tickStep),
                DateTime.MaxValue.AddTicks(-three * tickStep), DateTime.MaxValue.AddTicks(-two * tickStep), DateTime.MaxValue.AddTicks(-tickStep), DateTime.MaxValue),
            (TimeOnly.MinValue, TimeOnly.MinValue.Add(TimeSpan.FromTicks(tickStep)),
                    TimeOnly.MinValue.Add(TimeSpan.FromTicks(two * tickStep)), TimeOnly.MinValue.Add(TimeSpan.FromTicks(three * tickStep)),
                TimeOnly.MaxValue.Add(TimeSpan.FromTicks(-three * tickStep)), TimeOnly.MaxValue.Add(TimeSpan.FromTicks(-two * tickStep)),
                    TimeOnly.MaxValue.Add(TimeSpan.FromTicks(-tickStep)), TimeOnly.MaxValue),
            (TimeSpan.MinValue, TimeSpan.MinValue.Add(TimeSpan.FromTicks(tickStep)),
                    TimeSpan.MinValue.Add(TimeSpan.FromTicks(two * tickStep)), TimeSpan.MinValue.Add(TimeSpan.FromTicks(three * tickStep)),
                TimeSpan.MaxValue.Subtract(TimeSpan.FromTicks(three * tickStep)),
                    TimeSpan.MaxValue.Subtract(TimeSpan.FromTicks(two * tickStep)), TimeSpan.MaxValue.Subtract(TimeSpan.FromTicks(tickStep)), TimeSpan.MaxValue),
            (int.MinValue, int.MinValue + 1, int.MinValue + two, int.MinValue + three,
                int.MaxValue - three, int.MaxValue - two, int.MaxValue - 1, int.MaxValue),
            (byte.MinValue, (byte)1, (byte)two, (byte)three,
                (byte)(byte.MaxValue - three), (byte)(byte.MaxValue - two), (byte)(byte.MaxValue - 1), byte.MaxValue),
        ];

        foreach (var item in cases)
        {
            await CheckAsync(axis, [null, item.Low, null, item.LowHigh, null], [null, item.Low, item.LowMiddle, item.LowHigh, item.LowTail]);
            await CheckAsync(axis, [null, item.HighLow, null, item.High, null], [item.HighHead, item.HighLow, item.HighMiddle, item.High, null]);
        }
    }

    /// <summary>Checks every position in a partition, including both edges and the interior.</summary>
    /// <param name="axis">Ordered coordinates.</param>
    /// <param name="samples">Input values.</param>
    /// <param name="expected">Expected outputs.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(object?[] axis, object?[] samples, object?[] expected)
    {
        for (var position = 0; position < axis.Length; position++)
        {
            await Assert.That(FillProbe.At(axis, samples, position)).IsEqualTo(expected[position]);
        }
    }
}
