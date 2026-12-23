// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks preservation of indexed join rows across bitmap word boundaries.</summary>
public sealed class SqlIndexedJoinBitmapTests
{
    /// <summary>Matched chain heads on both sides of bitmap boundaries do not hide unmatched duplicate rows.</summary>
    /// <param name="kind">Outer join kind preserving the right side.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("RIGHT")]
    [Arguments("FULL")]
    public async Task Execute_MatchedHeadsAcrossBitmapBoundaries_PreservesUnmatchedChains(string kind)
    {
        const int firstWordBoundary = 32;
        const int secondWordBoundary = 64;
        const int lastUniqueKey = secondWordBoundary + 1;
        const int unmatchedDuplicateKey = 2;
        const int matchedDuplicateId = lastUniqueKey + 1;
        const int unmatchedDuplicateId = lastUniqueKey + 2;
        int[] matchedKeys = [0, firstWordBoundary - 1, firstWordBoundary, secondWordBoundary - 1, secondWordBoundary, lastUniqueKey];
        var right = new List<Row>();
        for (var key = 0; key <= lastUniqueKey; key++)
        {
            right.Add(CreateRow(key, key));
        }

        right.Add(CreateRow(firstWordBoundary, matchedDuplicateId));
        right.Add(CreateRow(unmatchedDuplicateKey, unmatchedDuplicateId));
        var left = new object[matchedKeys.Length];
        for (var index = 0; index < matchedKeys.Length; index++)
        {
            left[index] = matchedKeys[index];
        }

        var pairs = await SqlIndexedJoin.Execute(
            left.ToAsyncEnumerable(),
            right.ToAsyncEnumerable(),
            static key => key,
            static row => row["key"]!,
            kind,
            EqualityComparer<object>.Default,
            CancellationToken.None).ToArrayAsync();

        var expected = new List<(int? Left, int Right)>();
        foreach (var key in matchedKeys)
        {
            expected.Add((key, key));
            if (key == firstWordBoundary)
            {
                expected.Add((key, matchedDuplicateId));
            }
        }

        for (var key = 0; key <= lastUniqueKey; key++)
        {
            if (matchedKeys.Contains(key))
            {
                continue;
            }

            expected.Add((null, key));
            if (key == unmatchedDuplicateKey)
            {
                expected.Add((null, unmatchedDuplicateId));
            }
        }

        await Assert.That(pairs.Length).IsEqualTo(expected.Count);
        for (var index = 0; index < expected.Count; index++)
        {
            await Assert.That((int?)pairs[index].Left).IsEqualTo(expected[index].Left);
            await Assert.That((int)pairs[index].Right!["id"]!).IsEqualTo(expected[index].Right);
        }
    }

    /// <summary>Creates a build row with a distinct identity and integer join key.</summary>
    /// <param name="key">Integer join key.</param>
    /// <param name="id">Row identity.</param>
    /// <returns>The build row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> CreateRow(int key, int id) => new() { ["key"] = key, ["id"] = id };
}
