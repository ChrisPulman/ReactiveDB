// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks window growth and repeated ring wraps with extreme and duplicate integers.</summary>
public sealed class IntegerWindowGrowthTests
{
    /// <summary>Enough rows to wrap each tested frame multiple times.</summary>
    private const int RowCount = 805;

    /// <summary>Input batch length, deliberately unrelated to either frame width.</summary>
    private const int BatchSize = 41;

    /// <summary>Physical validity bits per word.</summary>
    private const int WordBits = 64;

    /// <summary>Checks every window against a scalar scan across multiple growths, wraps and batch boundaries.</summary>
    /// <param name="preceding">Rows before the current row.</param>
    /// <param name="following">Rows after the current row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(33, 33)]
    [Arguments(64, 64)]
    public async Task GrowsAndWraps(int preceding, int following)
    {
        var fixture = CreateFixture();
        var expected = Reference(fixture, preceding, following);
        var sentinel = new IntegerWindow(-1, -1, -1, -1, -1);
        var destination = new IntegerWindow[RowCount + 1];
        destination[RowCount] = sentinel;
        fixture.Batch(0, RowCount).WriteWindows(preceding, following, destination);
        var batches = Batches(fixture);
        var streamed = await batches.ToAsyncEnumerable().WindowsAsync(preceding, following, CancellationToken.None).ToArrayAsync();
        await Assert.That(streamed.Length).IsEqualTo(RowCount);
        await Assert.That(destination[RowCount]).IsEqualTo(sentinel);
        for (var index = 0; index < RowCount; index++)
        {
            await Assert.That((index, destination[index])).IsEqualTo((index, expected[index]));
            await Assert.That((index, streamed[index])).IsEqualTo((index, expected[index]));
            await Assert.That((index, streamed[index].Average)).IsEqualTo((index, expected[index].Average));
        }
    }

    /// <summary>Builds selected values with duplicates, nulls and repeated extrema.</summary>
    /// <returns>Input buffers.</returns>
    private static Fixture CreateFixture()
    {
        const int nullPeriod = 11;
        const int duplicatePeriod = 3;
        var values = new int[RowCount];
        var mask = new ulong[(RowCount + WordBits - 1) / WordBits];
        var selection = new int[RowCount];
        for (var index = 0; index < RowCount; index++)
        {
            values[index] = (index & 1) == 0 ? int.MaxValue : int.MinValue;
            if (index % nullPeriod != 0)
            {
                mask[index / WordBits] |= 1UL << (index % WordBits);
            }

            selection[index] = (uint)index % duplicatePeriod == 1 ? index - 1 : index;
        }

        return new(values, mask, selection);
    }

    /// <summary>Splits logical rows into batches while retaining the shared physical buffers.</summary>
    /// <param name="fixture">Input buffers.</param>
    /// <returns>Nonempty and empty batches.</returns>
    private static IntegerBatch[] Batches(Fixture fixture)
    {
        var result = new List<IntegerBatch> { default };
        for (var offset = 0; offset < RowCount; offset += BatchSize)
        {
            result.Add(fixture.Batch(offset, Math.Min(BatchSize, RowCount - offset)));
        }

        result.Add(default);
        return [.. result];
    }

    /// <summary>Scans each trimmed frame directly, without a rolling accumulator.</summary>
    /// <param name="fixture">Input buffers.</param>
    /// <param name="preceding">Rows before the current row.</param>
    /// <param name="following">Rows after the current row.</param>
    /// <returns>Expected frames in logical order.</returns>
    private static IntegerWindow[] Reference(Fixture fixture, int preceding, int following)
    {
        var result = new IntegerWindow[RowCount];
        for (var index = 0; index < RowCount; index++)
        {
            var start = Math.Max(0, index - preceding);
            var end = Math.Min(RowCount - 1, index + following);
            var count = 0;
            long sum = 0;
            int? minimum = null;
            int? maximum = null;
            for (var lane = start; lane <= end; lane++)
            {
                var physical = fixture.Selection[lane];
                if ((fixture.Mask[physical / WordBits] & (1UL << (physical % WordBits))) == 0)
                {
                    continue;
                }

                var value = fixture.Values[physical];
                count++;
                sum += value;
                minimum = Math.Min(minimum ?? int.MaxValue, value);
                maximum = Math.Max(maximum ?? int.MinValue, value);
            }

            result[index] = new(end - start + 1, count, count == 0 ? null : sum, minimum, maximum);
        }

        return result;
    }

    /// <summary>Physical input and its validity and logical selection buffers.</summary>
    /// <param name="Values">Physical values.</param>
    /// <param name="Mask">Physical validity words.</param>
    /// <param name="Selection">Logical-to-physical indices.</param>
    private readonly record struct Fixture(int[] Values, ulong[] Mask, int[] Selection)
    {
        /// <summary>Creates a borrowed logical batch over the shared buffers.</summary>
        /// <param name="offset">First logical row.</param>
        /// <param name="count">Number of logical rows.</param>
        /// <returns>Borrowed batch.</returns>
        internal IntegerBatch Batch(int offset, int count) => new(
            Values,
            (ReadOnlyMemory<ulong>)Mask,
            new ReadOnlyMemory<int>(Selection, offset, count));
    }
}
