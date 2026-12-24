// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks very wide legal windows over short asynchronous input.</summary>
public sealed class IntegerWindowWideTests
{
    /// <summary>Frame with preceding rows only.</summary>
    private const int PrecedingOnly = 0;

    /// <summary>Frame with following rows only.</summary>
    private const int FollowingOnly = 1;

    /// <summary>Frame with both preceding and following rows.</summary>
    private const int BothDirections = 2;

    /// <summary>Number of sides sharing the mixed frame extent.</summary>
    private const int DirectionCount = 2;

    /// <summary>First non-null value and the count of valid values.</summary>
    private const int First = 2;

    /// <summary>Second non-null value.</summary>
    private const int Second = 4;

    /// <summary>Number of input rows including the null.</summary>
    private const int RowCount = 3;

    /// <summary>Sum of non-null values.</summary>
    private const long Total = 6;

    /// <summary>First batch values including the null lane placeholder.</summary>
    private static readonly int[] FirstValues = [First, 0];

    /// <summary>Validity bits for the first batch.</summary>
    private static readonly ulong[] FirstValidity = [1];

    /// <summary>Second batch values.</summary>
    private static readonly int[] SecondValues = [Second];

    /// <summary>A maximum-width frame completes for a tiny stream and trims to its available rows.</summary>
    /// <param name="shape">The distribution of preceding and following rows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PrecedingOnly)]
    [Arguments(FollowingOnly)]
    [Arguments(BothDirections)]
    public async Task MaximumLegalWidthUsesOnlyAvailableRows(int shape)
    {
        var extent = Array.MaxLength - 1;
        var half = extent / DirectionCount;
        (int Preceding, int Following) frame = shape switch
        {
            PrecedingOnly => (extent, 0),
            FollowingOnly => (0, extent),
            _ => (half, extent - half),
        };

        var firstOnly = new IntegerWindow(1, 1, First, First, First);
        var firstWithNull = new IntegerWindow(First, 1, First, First, First);
        var nullWithSecond = new IntegerWindow(First, 1, Second, Second, Second);
        var secondOnly = new IntegerWindow(1, 1, Second, Second, Second);
        var all = new IntegerWindow(RowCount, First, Total, First, Second);
        IntegerWindow[] expected = shape switch
        {
            PrecedingOnly => [firstOnly, firstWithNull, all],
            FollowingOnly => [all, nullWithSecond, secondOnly],
            _ => [all, all, all],
        };

        var actual = await Batches().WindowsAsync(frame.Preceding, frame.Following, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(RowCount);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Yields three logical rows in two batches, with a null between valid values.</summary>
    /// <returns>The short asynchronous batch stream.</returns>
    private static async IAsyncEnumerable<IntegerBatch> Batches()
    {
        yield return new IntegerBatch(FirstValues, FirstValidity, null);
        await Task.Yield();
        yield return new IntegerBatch(SecondValues, null, null);
    }
}
