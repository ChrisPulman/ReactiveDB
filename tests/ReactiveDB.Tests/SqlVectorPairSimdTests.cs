// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks pairwise SIMD comparisons against independent scalar comparisons.</summary>
public sealed class SqlVectorPairSimdTests
{
    /// <summary>Number of bits in one validity word.</summary>
    private const int BitsPerWord = 64;

    /// <summary>Number of value pairs in the repeating pattern.</summary>
    private const int PatternLength = 6;

    /// <summary>Second pattern position and alternating-row period.</summary>
    private const int Second = 2;

    /// <summary>Third pattern position and null-row period.</summary>
    private const int Third = 3;

    /// <summary>Fourth pattern position.</summary>
    private const int Fourth = 4;

    /// <summary>Fifth validity scenario.</summary>
    private const int Fifth = 5;

    /// <summary>Marker for unwritten destination entries.</summary>
    private const int Unwritten = -1;

    /// <summary>Every comparison preserves row order and excludes nulls in vectors and tails.</summary>
    /// <param name="comparisonValue">Comparison to exercise.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((int)VectorComparison.Equal)]
    [Arguments((int)VectorComparison.NotEqual)]
    [Arguments((int)VectorComparison.Less)]
    [Arguments((int)VectorComparison.LessOrEqual)]
    [Arguments((int)VectorComparison.Greater)]
    [Arguments((int)VectorComparison.GreaterOrEqual)]
    public async Task MatchesScalarAcrossLengthsAndValidity(int comparisonValue)
    {
        var comparison = (VectorComparison)comparisonValue;
        int[] lengths = [0, 1, Vector<long>.Count - 1, Vector<long>.Count, Vector<long>.Count + 1, BitsPerWord, BitsPerWord + Vector<long>.Count + 1];
        foreach (var length in lengths)
        {
            var left = new long[length];
            var right = new long[length];
            for (var row = 0; row < length; row++)
            {
                (left[row], right[row]) = (row % PatternLength) switch
                {
                    0 => (long.MinValue, long.MaxValue),
                    1 => (long.MaxValue, long.MinValue),
                    Second => (long.MinValue, long.MinValue),
                    Third => (0, 0),
                    Fourth => (-1, 1),
                    _ => (1, -1),
                };
            }

            // Exercise absent masks, independent nulls, overlapping nulls, and all-null columns.
            for (var validityCase = 0; validityCase < PatternLength; validityCase++)
            {
                await CheckAsync(left, right, comparison, validityCase);
            }
        }
    }

    /// <summary>Cancellation is observed even when there are no input lanes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelledBeforeEmptyOrNonEmptyInput()
    {
        var empty = Column([], null);
        var full = Column(new long[Vector<long>.Count + 1], null);
        var cancellation = new CancellationToken(true);
        await Assert.That(() => SqlPairSimd.Filter(empty, empty, VectorComparison.Equal, [], cancellation)).Throws<OperationCanceledException>();
        await Assert.That(() => SqlPairSimd.Filter(full, full, VectorComparison.Equal, new int[full.Length], cancellation)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks one mask configuration against the scalar comparison.</summary>
    /// <param name="left">Left values.</param>
    /// <param name="right">Right values.</param>
    /// <param name="comparison">Requested ordering.</param>
    /// <param name="validityCase">Mask combination.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(long[] left, long[] right, VectorComparison comparison, int validityCase)
    {
        var length = left.Length;
        bool LeftValid(int row) => validityCase switch
        {
            1 or Third => row % Third != 0,
            Fourth => false,
            Fifth => row % Second == 0,
            _ => true,
        };

        bool RightValid(int row) => validityCase switch
        {
            Second => (uint)row % Third != 1,
            Third => row % Third != 0,
            Fifth => row % Second != 0,
            _ => true,
        };

        var leftColumn = Column(left, validityCase is 0 or Second ? null : Mask(length, LeftValid));
        var rightColumn = Column(right, validityCase is 0 or 1 or Fourth ? null : Mask(length, RightValid));
        var expected = Expected(left, right, comparison, LeftValid, RightValid);
        var actual = new int[length + 1];
        Array.Fill(actual, Unwritten);
        var count = SqlPairSimd.Filter(leftColumn, rightColumn, comparison, actual, CancellationToken.None);

        await Assert.That(count).IsEqualTo(expected.Count);
        for (var index = 0; index < count; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }

        await Assert.That(actual[count]).IsEqualTo(Unwritten);
    }

    /// <summary>Computes expected indices independently.</summary>
    /// <param name="left">Left values.</param>
    /// <param name="right">Right values.</param>
    /// <param name="comparison">Requested ordering.</param>
    /// <param name="leftValid">Left validity.</param>
    /// <param name="rightValid">Right validity.</param>
    /// <returns>Matching positions.</returns>
    private static List<int> Expected(long[] left, long[] right, VectorComparison comparison, Func<int, bool> leftValid, Func<int, bool> rightValid)
    {
        var expected = new List<int>();
        for (var row = 0; row < left.Length; row++)
        {
            if (leftValid(row) && rightValid(row) && Matches(left[row], right[row], comparison))
            {
                expected.Add(row);
            }
        }

        return expected;
    }

    /// <summary>Creates a flat column with an optional validity mask.</summary>
    /// <param name="values">Physical values.</param>
    /// <param name="validity">Validity words or null for all valid.</param>
    /// <returns>Borrowed flat column.</returns>
    private static VectorColumn<long> Column(long[] values, ulong[]? validity) =>
        new(VectorEncoding.Flat, values, default, validity is null ? null : new ReadOnlyMemory<ulong>(validity), values.Length, 0, 0, false);

    /// <summary>Constructs validity words from a per-row predicate.</summary>
    /// <param name="length">Physical row count.</param>
    /// <param name="valid">Validity predicate.</param>
    /// <returns>Validity words.</returns>
    private static ulong[] Mask(int length, Func<int, bool> valid)
    {
        var mask = new ulong[(length + BitsPerWord - 1) / BitsPerWord];
        for (var row = 0; row < length; row++)
        {
            if (valid(row))
            {
                mask[row / BitsPerWord] |= 1UL << (row % BitsPerWord);
            }
        }

        return mask;
    }

    /// <summary>Evaluates SQL ordering without using the vector selection implementation.</summary>
    /// <param name="left">Left value.</param>
    /// <param name="right">Right value.</param>
    /// <param name="comparison">Comparison operator.</param>
    /// <returns>Whether the values match.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The comparison is not supported.</exception>
    private static bool Matches(long left, long right, VectorComparison comparison) => comparison switch
    {
        VectorComparison.Equal => left == right,
        VectorComparison.NotEqual => left != right,
        VectorComparison.Less => left < right,
        VectorComparison.LessOrEqual => left <= right,
        VectorComparison.Greater => left > right,
        VectorComparison.GreaterOrEqual => left >= right,
        _ => throw new ArgumentOutOfRangeException(nameof(comparison)),
    };
}
