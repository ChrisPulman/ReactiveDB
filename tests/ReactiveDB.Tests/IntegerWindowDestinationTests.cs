// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks destination slices and empty integer windows.</summary>
public sealed class IntegerWindowDestinationTests
{
    /// <summary>Number of fixture rows.</summary>
    private const int RowCount = 3;

    /// <summary>Second output index in the destination.</summary>
    private const int SecondIndex = 2;

    /// <summary>Number of rows in a trimmed edge frame.</summary>
    private const int EdgeRows = 2;

    /// <summary>Destination slice length including an untouched element.</summary>
    private const int SliceLength = 4;

    /// <summary>Destination array length.</summary>
    private const int DestinationLength = 6;

    /// <summary>First unwritten element of the supplied slice.</summary>
    private const int SuffixIndex = 4;

    /// <summary>Last element outside the supplied slice.</summary>
    private const int LastIndex = 5;

    /// <summary>Sentinel value for detecting unwanted writes.</summary>
    private const int SentinelValue = 99;

    /// <summary>First fixture value.</summary>
    private const int First = 2;

    /// <summary>Second fixture value.</summary>
    private const int Second = 4;

    /// <summary>Third fixture value and first window sum.</summary>
    private const int Third = 6;

    /// <summary>Full window sum.</summary>
    private const long FullSum = 12;

    /// <summary>Final window sum.</summary>
    private const long FinalSum = 10;

    /// <summary>Writes only the requested slice prefix and preserves every surrounding element.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SliceAndSuffixRemainBounded()
    {
        int[] values = [First, Second, Third];
        var batch = new IntegerBatch(values, null, null);
        IntegerWindow marker = new(1, 1, SentinelValue, SentinelValue, SentinelValue);
        var destination = new IntegerWindow[DestinationLength];
        Array.Fill(destination, marker);
        batch.WriteWindows(1, 1, destination.AsSpan(1, SliceLength));
        await Assert.That(destination[0]).IsEqualTo(marker);
        await Assert.That(destination[1]).IsEqualTo(new(EdgeRows, EdgeRows, Third, First, Second));
        await Assert.That(destination[SecondIndex]).IsEqualTo(new(RowCount, RowCount, FullSum, First, Third));
        await Assert.That(destination[RowCount]).IsEqualTo(new(EdgeRows, EdgeRows, FinalSum, Second, Third));
        await Assert.That(destination[SuffixIndex]).IsEqualTo(marker);
        await Assert.That(destination[LastIndex]).IsEqualTo(marker);
    }

    /// <summary>Empty batches and present empty selections leave destination slices untouched.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInputsDoNotWrite()
    {
        IntegerWindow marker = new(1, 1, SentinelValue, SentinelValue, SentinelValue);
        IntegerWindow[] destination = [marker, marker, marker];
        default(IntegerBatch).WriteWindows(0, 0, destination.AsSpan(1));
        int[] values = [First, Second];
        var emptySelection = new IntegerBatch(values, null, ReadOnlyMemory<int>.Empty);
        emptySelection.WriteWindows(1, 1, destination.AsSpan(1));
        foreach (var value in destination)
        {
            await Assert.That(value).IsEqualTo(marker);
        }
    }

    /// <summary>Null lanes count as rows while every reduction remains null.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AllNullSelectedWindows()
    {
        int[] values = [First, Second, Third];
        ulong[] validity = [0];
        int[] selection = [2, 0, 2];
        var batch = new IntegerBatch(values, validity, selection);
        var destination = new IntegerWindow[RowCount];
        batch.WriteWindows(EdgeRows, 1, destination);
        await Assert.That(destination[0]).IsEqualTo(new(EdgeRows, 0, null, null, null));
        await Assert.That(destination[1]).IsEqualTo(new(RowCount, 0, null, null, null));
        await Assert.That(destination[SecondIndex]).IsEqualTo(new(RowCount, 0, null, null, null));
        foreach (var value in destination)
        {
            await Assert.That(value.Average).IsNull();
        }
    }
}
