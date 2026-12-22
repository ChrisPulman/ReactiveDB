// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks inclusive index ranges against independently ordered fixture rows.</summary>
public sealed class SqliteSeekRangeTests
{
    /// <summary>Interior lower key.</summary>
    private const long InteriorLower = -4L;

    /// <summary>Interior upper key.</summary>
    private const long InteriorUpper = 4L;

    /// <summary>Low outer endpoint.</summary>
    private const long OuterLow = -20L;

    /// <summary>Low inner endpoint.</summary>
    private const long InnerLow = -15L;

    /// <summary>High inner endpoint.</summary>
    private const long InnerHigh = 15L;

    /// <summary>High outer endpoint.</summary>
    private const long OuterHigh = 20L;

    /// <summary>Number of fixture records.</summary>
    private const int RowCount = 240;

    /// <summary>Number of tags per leading key.</summary>
    private const int TagsPerKey = 10;

    /// <summary>Offset of the first fixture key.</summary>
    private const int KeyOffset = 12;

    /// <summary>Checks unbounded, prefix, complete, and descending endpoints across index pages.</summary>
    /// <returns>The asynchronous verification.</returns>
    [Test]
    public async Task InclusiveRangesFollowStorageOrder()
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        (object?[] Lower, object?[] Upper)[] ranges =
        [
            ([], []),
            ([], [0L]),
            ([0L], []),
            ([InteriorLower], [InteriorUpper]),
            ([InteriorLower], [InteriorUpper, "T5"]),
            ([InteriorLower, "T5"], [InteriorUpper]),
            ([InteriorLower, "T7"], [InteriorUpper, "T2"]),
            ([0L, "T8"], [0L, "T2"]),
            ([0L, "T5"], [0L, "T5"]),
            ([OuterLow], [InnerLow]),
            ([InnerHigh], [OuterHigh]),
        ];
        var ordered = new List<object?[]>(RowCount);
        for (var key = -KeyOffset; key < KeyOffset; key++)
        {
            for (var tag = TagsPerKey - 1; tag >= 0; tag--)
            {
                ordered.Add([(long)key, $"t{tag}", (long)((((key + KeyOffset) * TagsPerKey) + tag) + 1)]);
            }
        }

        foreach (var (lower, upper) in ranges)
        {
            var expected = new List<object?[]>();
            foreach (var row in ordered)
            {
                if (Compare(row, lower) >= 0 && Compare(row, upper) <= 0)
                {
                    expected.Add(row);
                }
            }

            var actual = new List<IReadOnlyList<object?>>();
            await foreach (var row in snapshot.ReadIndexRangeAsync("ix_mix", lower, upper, CancellationToken.None))
            {
                actual.Add(row);
            }

            await Assert.That(actual.Count).IsEqualTo(expected.Count);
            for (var index = 0; index < expected.Count; index++)
            {
                await Assert.That(actual[index].Count).IsEqualTo(expected[index].Length);
                for (var column = 0; column < expected[index].Length; column++)
                {
                    await Assert.That(actual[index][column]).IsEqualTo(expected[index][column]);
                }
            }
        }
    }

    /// <summary>Compares a fixture row against a possibly abbreviated endpoint.</summary>
    /// <param name="row">The fixture row.</param>
    /// <param name="endpoint">The inclusive endpoint.</param>
    /// <returns>The storage ordering comparison.</returns>
    private static int Compare(object?[] row, object?[] endpoint)
    {
        if (endpoint.Length == 0)
        {
            return 0;
        }

        var leading = ((long)row[0]!).CompareTo((long)endpoint[0]!);
        return leading != 0 || endpoint.Length == 1
            ? leading
            : -StringComparer.OrdinalIgnoreCase.Compare((string)row[1]!, (string)endpoint[1]!);
    }
}
