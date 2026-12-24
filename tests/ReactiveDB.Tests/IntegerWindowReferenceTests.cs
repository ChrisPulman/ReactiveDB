// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares integer row windows with an independent scalar reference.</summary>
public sealed class IntegerWindowReferenceTests
{
    /// <summary>Number of validity bits in a word.</summary>
    private const int BitsPerWord = 64;

    /// <summary>Input lengths cover empty inputs, short tails and validity word boundaries.</summary>
    private static readonly int[] Lengths = [0, 1, 2, 7, 16, 63, 64, 65, 71];

    /// <summary>Frame radii include current-only, forward, backward, centered and full-input windows.</summary>
    private static readonly int[] Radii = [0, 1, 3, 80];

    /// <summary>Checks varied values and physical masks against every combination of frame bounds.</summary>
    /// <param name="validityMode">Zero for no mask, one for a mixed mask, two for all null.</param>
    /// <param name="selected">Whether logical rows use a repeated physical selection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(1, false)]
    [Arguments(2, false)]
    [Arguments(0, true)]
    [Arguments(1, true)]
    [Arguments(2, true)]
    public async Task MatchesScalarWindows(int validityMode, bool selected)
    {
        const int sentinelValue = 7;
        foreach (var length in Lengths)
        {
            var values = Values(length);
            var mask = Validity(length, validityMode);
            var selection = selected ? Selection(length) : null;
            var validity = mask is null ? (ReadOnlyMemory<ulong>?)null : mask.AsMemory();
            var indices = selection is null ? (ReadOnlyMemory<int>?)null : selection.AsMemory();
            var batch = new IntegerBatch(values, validity, indices);
            foreach (var preceding in Radii)
            {
                foreach (var following in Radii)
                {
                    var expected = Reference(values, mask, selection, preceding, following);
                    var actual = new IntegerWindow[batch.Count + 1];
                    var sentinel = new IntegerWindow(1, 1, sentinelValue, sentinelValue, sentinelValue);
                    actual[^1] = sentinel;
                    batch.WriteWindows(preceding, following, actual);
                    var sameRows = actual.AsSpan(0, batch.Count).SequenceEqual(expected);
                    var sameAverages = AveragesMatch(actual, expected);
                    await Assert.That(sameRows).IsTrue();
                    await Assert.That(sameAverages).IsTrue();
                    await Assert.That(actual[^1]).IsEqualTo(sentinel);
                }
            }
        }
    }

    /// <summary>Generates mixed signed values with repeated numeric extremes.</summary>
    /// <param name="length">Physical row count.</param>
    /// <returns>Physical values.</returns>
    private static int[] Values(int length)
    {
        const int cycle = 4;
        const int multiplier = 104_729;
        const int midpoint = 3_000_000;
        var result = new int[length];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = (index % cycle) switch
            {
                0 => int.MinValue,
                1 => int.MaxValue,
                _ => (index * multiplier) - midpoint,
            };
        }

        return result;
    }

    /// <summary>Generates the requested physical validity mask.</summary>
    /// <param name="length">Physical row count.</param>
    /// <param name="mode">Mask selection.</param>
    /// <returns>A validity mask, or null for all valid.</returns>
    private static ulong[]? Validity(int length, int mode)
    {
        const int period = 5;
        if (mode == 0)
        {
            return null;
        }

        var result = new ulong[(length + BitsPerWord - 1) / BitsPerWord];
        for (var index = 0; index < length; index++)
        {
            if (mode == 1 && (index + length) % period != 0)
            {
                result[index / BitsPerWord] |= 1UL << (index % BitsPerWord);
            }
        }

        return result;
    }

    /// <summary>Generates logical rows with reordered and repeated physical indices.</summary>
    /// <param name="length">Physical row count.</param>
    /// <returns>Selected physical indices.</returns>
    private static int[] Selection(int length)
    {
        const int extraDivisor = 2;
        const int stride = 17;
        var result = new int[length + (length / extraDivisor)];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = ((index * stride) + (length / extraDivisor)) % length;
        }

        return result;
    }

    /// <summary>Evaluates each window directly in logical row order.</summary>
    /// <param name="values">Physical values.</param>
    /// <param name="mask">Optional physical validity.</param>
    /// <param name="selection">Optional logical selection.</param>
    /// <param name="preceding">Rows before the current row.</param>
    /// <param name="following">Rows after the current row.</param>
    /// <returns>Expected ordered windows.</returns>
    private static IntegerWindow[] Reference(int[] values, ulong[]? mask, int[]? selection, int preceding, int following)
    {
        var count = selection?.Length ?? values.Length;
        var result = new IntegerWindow[count];
        for (var row = 0; row < count; row++)
        {
            var first = Math.Max(0, row - preceding);
            var last = Math.Min(count - 1, row + following);
            result[row] = ReferenceWindow(values, mask, selection, first, last);
        }

        return result;
    }

    /// <summary>Evaluates one inclusive window in logical row order.</summary>
    /// <param name="values">Physical values.</param>
    /// <param name="mask">Optional physical validity.</param>
    /// <param name="selection">Optional logical selection.</param>
    /// <param name="first">First logical row.</param>
    /// <param name="last">Last logical row.</param>
    /// <returns>Expected window statistics.</returns>
    private static IntegerWindow ReferenceWindow(int[] values, ulong[]? mask, int[]? selection, int first, int last)
    {
        var nonNull = 0;
        long sum = 0;
        int? minimum = null;
        int? maximum = null;
        for (var position = first; position <= last; position++)
        {
            var physical = selection is null ? position : selection[position];
            if (mask is not null && (mask[physical / BitsPerWord] & (1UL << (physical % BitsPerWord))) == 0)
            {
                continue;
            }

            var value = values[physical];
            sum += value;
            nonNull++;
            minimum = Math.Min(minimum ?? int.MaxValue, value);
            maximum = Math.Max(maximum ?? int.MinValue, value);
        }

        return new(last - first + 1, nonNull, nonNull == 0 ? null : sum, minimum, maximum);
    }

    /// <summary>Checks averages independently of the result's derived property.</summary>
    /// <param name="actual">Written windows including a suffix sentinel.</param>
    /// <param name="expected">Scalar windows.</param>
    /// <returns>Whether every average agrees.</returns>
    private static bool AveragesMatch(IntegerWindow[] actual, IntegerWindow[] expected)
    {
        for (var index = 0; index < expected.Length; index++)
        {
            var reference = expected[index];
            var average = reference.Count == 0 ? (double?)null : (double)reference.Sum!.Value / reference.Count;
            if (!Nullable.Equals(actual[index].Average, average))
            {
                return false;
            }
        }

        return true;
    }
}
