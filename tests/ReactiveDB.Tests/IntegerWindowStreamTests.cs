// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks streaming integer windows across batch boundaries.</summary>
public sealed class IntegerWindowStreamTests
{
    /// <summary>Two rows in a frame or batch segment.</summary>
    private const int Two = 2;

    /// <summary>Three rows in a frame.</summary>
    private const int Three = 3;

    /// <summary>Frame extending beyond the input.</summary>
    private const int Wide = 12;

    /// <summary>Physical values including values hidden by the validity mask.</summary>
    private static readonly int[] Values = [4, -5, 42, 7, 9, 100, -1];

    /// <summary>Physical validity excluding indices two and five.</summary>
    private static readonly ulong[] Validity = [0b1011011];

    /// <summary>Logical order with repeated valid and null indices.</summary>
    private static readonly int[] Selection = [3, 2, 0, 6, 3, 1, 4, 2];

    /// <summary>Uneven split sizes summing to the selected row count.</summary>
    private static readonly int[] Segments = [1, 2, 1, 3, 1];

    /// <summary>Async windows match one contiguous logical batch for asymmetric and trimmed frames.</summary>
    /// <param name="preceding">Rows before the current lane.</param>
    /// <param name="following">Rows after the current lane.</param>
    /// <param name="singleRows">Whether every nonempty batch has one lane.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 0, false)]
    [Arguments(Two, 0, false)]
    [Arguments(0, Three, false)]
    [Arguments(1, Two, false)]
    [Arguments(1, Two, true)]
    [Arguments(Wide, Wide, true)]
    public async Task SplitBatchesMatchSingleLogicalBatch(int preceding, int following, bool singleRows)
    {
        var full = new IntegerBatch(Values, Validity, Selection);
        var expected = new IntegerWindow[Selection.Length];
        full.WriteWindows(preceding, following, expected);
        var actual = await Batches(singleRows).ToAsyncEnumerable()
            .WindowsAsync(preceding, following, CancellationToken.None).ToArrayAsync();

        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
            await Assert.That(actual[index].Average).IsEqualTo(expected[index].Average);
        }

        if (preceding != 1 || following != Two)
        {
            return;
        }

        const int lastValue = 9;
        await Assert.That(actual[^1]).IsEqualTo(new(Two, 1, lastValue, lastValue, lastValue));
    }

    /// <summary>Splits a shared physical batch while inserting empty batches at several boundaries.</summary>
    /// <param name="singleRows">Whether each nonempty segment has one lane.</param>
    /// <returns>Borrowed batches in logical order.</returns>
    private static IntegerBatch[] Batches(bool singleRows)
    {
        var batches = new List<IntegerBatch> { default };
        var offset = 0;
        while (offset < Selection.Length)
        {
            var length = singleRows ? 1 : Segments[batches.Count / Two];
            batches.Add(new(Values, Validity, Selection.AsMemory(offset, length)));
            batches.Add(default);
            offset += length;
        }

        return [.. batches];
    }
}
