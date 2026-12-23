// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Checks preservation of matches and cached keys when integer indexes promote.</summary>
public sealed class SqlIndexedJoinPromotionTests
{
    /// <summary>Mixed build keys retain duplicate matches and evaluate each selector once.</summary>
    /// <param name="kind">Join kind.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("INNER")]
    [Arguments("LEFT")]
    [Arguments("RIGHT")]
    [Arguments("FULL")]
    public async Task MixedBuildKeysPreserveMatches(string kind)
    {
        const decimal secondKey = 2M;
        const int thirdKey = 3;
        object[] left = [1, 2L, 3M];
        Row[] right = [CreateRow(1, "a"), CreateRow(1L, "b"), CreateRow(secondKey, "c"), CreateRow(thirdKey, "d")];
        var leftCalls = new int[left.Length];
        var rightCalls = new int[right.Length];
        var result = await SqlIndexedJoin.Execute(
            left.ToAsyncEnumerable(),
            right.ToAsyncEnumerable(),
            item =>
            {
                leftCalls[Array.IndexOf(left, item)]++;
                return item;
            },
            row =>
            {
                rightCalls[Array.IndexOf(right, row)]++;
                return row["key"]!;
            },
            kind,
            NumericComparer.Instance,
            CancellationToken.None).ToArrayAsync();

        string[] expected = ["a", "b", "c", "d"];
        await Assert.That(result.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < result.Length; index++)
        {
            await Assert.That(result[index].Right!["id"]).IsEqualTo(expected[index]);
            await Assert.That(NumericComparer.Instance.Equals(result[index].Left, result[index].Right!["key"])).IsTrue();
        }

        await AssertSelectorsOnce(leftCalls, rightCalls);
    }

    /// <summary>Promotion after an emitted match retains match tracking and right group order.</summary>
    /// <param name="kind">Join kind.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("INNER")]
    [Arguments("LEFT")]
    [Arguments("RIGHT")]
    [Arguments("FULL")]
    public async Task ProbePromotionPreservesEmittedMatchesAndUnmatchedGroups(string kind)
    {
        const int secondKey = 2;
        const int thirdKey = 3;
        object[] left = [1, 1L, 4M];
        Row[] right = [CreateRow(1, "matched"), CreateRow(secondKey, "two-a"), CreateRow(thirdKey, "three"), CreateRow(secondKey, "two-b")];
        var leftCalls = new int[left.Length];
        var rightCalls = new int[right.Length];
        await using var enumerator = SqlIndexedJoin.Execute(
            left.ToAsyncEnumerable(),
            right.ToAsyncEnumerable(),
            item =>
            {
                leftCalls[Array.IndexOf(left, item)]++;
                return item;
            },
            row =>
            {
                rightCalls[Array.IndexOf(right, row)]++;
                return row["key"]!;
            },
            kind,
            NumericComparer.Instance,
            CancellationToken.None).GetAsyncEnumerator();

        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(enumerator.Current.Left).IsEqualTo(left[0]);
        await Assert.That(enumerator.Current.Right).IsEqualTo(right[0]);
        await Assert.That(leftCalls[1]).IsEqualTo(0);
        await Assert.That(leftCalls[2]).IsEqualTo(0);

        var remaining = new List<SqlJoinPair>();
        while (await enumerator.MoveNextAsync())
        {
            remaining.Add(enumerator.Current);
        }

        var preservesLeft = kind is "LEFT" or "FULL";
        var preservesRight = kind is "RIGHT" or "FULL";
        Row[] unmatched = [right[1], right[3], right[2]];
        await Assert.That(remaining.Count).IsEqualTo(1 + (preservesLeft ? 1 : 0) + (preservesRight ? unmatched.Length : 0));
        await Assert.That(remaining[0].Left).IsEqualTo(left[1]);
        await Assert.That(remaining[0].Right).IsEqualTo(right[0]);
        var unmatchedStart = 1;
        if (preservesLeft)
        {
            await Assert.That(remaining[1].Left).IsEqualTo(left[2]);
            await Assert.That(remaining[1].Right).IsNull();
            unmatchedStart++;
        }

        for (var index = 0; preservesRight && index < unmatched.Length; index++)
        {
            await Assert.That(remaining[unmatchedStart + index].Left).IsNull();
            await Assert.That(remaining[unmatchedStart + index].Right).IsEqualTo(unmatched[index]);
        }

        await AssertSelectorsOnce(leftCalls, rightCalls);
    }

    /// <summary>Creates a keyed row with a stable identity for ordering assertions.</summary>
    /// <param name="key">Numeric key.</param>
    /// <param name="id">Row identity.</param>
    /// <returns>The row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> CreateRow(object key, string id) => new() { ["key"] = key, ["id"] = id };

    /// <summary>Checks that each row's cached key was evaluated once.</summary>
    /// <param name="leftCalls">Left selector counts.</param>
    /// <param name="rightCalls">Right selector counts.</param>
    /// <returns>Assertion operation.</returns>
    private static async Task AssertSelectorsOnce(int[] leftCalls, int[] rightCalls)
    {
        foreach (var calls in leftCalls)
        {
            await Assert.That(calls).IsEqualTo(1);
        }

        foreach (var calls in rightCalls)
        {
            await Assert.That(calls).IsEqualTo(1);
        }
    }

    /// <summary>Compares numeric keys by their decimal values across runtime types.</summary>
    private sealed class NumericComparer : IEqualityComparer<object>
    {
        /// <summary>Gets the shared numeric comparer.</summary>
        public static NumericComparer Instance { get; } = new();

        /// <inheritdoc/>
        public new bool Equals(object? x, object? y) => Convert.ToDecimal(x, CultureInfo.InvariantCulture) == Convert.ToDecimal(y, CultureInfo.InvariantCulture);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int GetHashCode(object obj) => Convert.ToDecimal(obj, CultureInfo.InvariantCulture).GetHashCode();
    }
}
