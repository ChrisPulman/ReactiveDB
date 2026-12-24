// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB.Tests;

/// <summary>Compares indexed SQL join ordering directly with the existing hash join.</summary>
public sealed class SqlIndexedJoinOrderTests
{
    /// <summary>Preserves every pair and its encounter order for each outer join mode.</summary>
    /// <param name="kind">SQL join mode.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("INNER")]
    [Arguments("LEFT")]
    [Arguments("RIGHT")]
    [Arguments("FULL")]
    public async Task IndexedJoinMatchesOuterHashJoinOrder(string kind)
    {
        const int matchingKey = 2;
        const int cartesianKey = 4;
        const int lastKey = 6;
        const int firstUnmatchedKey = 7;
        const int secondUnmatchedKey = 8;
        const int leftUnmatchedKey = 9;
        (int?[] Left, int?[] Right)[] cases =
        [
            ([matchingKey, 1, matchingKey, leftUnmatchedKey, null, 1], [1, matchingKey, 1, matchingKey]),
            ([matchingKey, leftUnmatchedKey, null, matchingKey], [firstUnmatchedKey, null, secondUnmatchedKey, matchingKey, firstUnmatchedKey, null, secondUnmatchedKey, matchingKey, lastKey]),
            ([null, 1, null], [null, matchingKey, null]),
            ([], [firstUnmatchedKey, null, secondUnmatchedKey, firstUnmatchedKey, null, secondUnmatchedKey]),
            ([matchingKey, null, matchingKey], []),
            ([], []),
            ([cartesianKey, cartesianKey], [cartesianKey, cartesianKey, cartesianKey]),
        ];
        foreach (var (leftKeys, rightKeys) in cases)
        {
            var left = MakeRows(leftKeys);
            var right = MakeRows(rightKeys);
            Func<object, object> leftKey = static row => ((Row)row)["key"]!;
            Func<Row, object> rightKey = static row => row["key"]!;
            Func<object, (object? Left, Row? Right)>? leftOnly = kind is "LEFT" or "FULL"
                ? static row => (row, null)
                : null;
            Func<Row, (object? Left, Row? Right)>? rightOnly = kind is "RIGHT" or "FULL"
                ? static row => (null, row)
                : null;
            Func<object, Row, (object? Left, Row? Right)> both = static (l, r) => (l, r);
            var expected = await Stream<object>(left).OuterHashJoin(
                Stream(right),
                leftKey,
                rightKey,
                (both, leftOnly, rightOnly),
                EqualityComparer<object>.Default,
                CancellationToken.None).ToArrayAsync();
            var actual = await SqlIndexedJoin.Execute(
                Stream<object>(left),
                Stream(right),
                leftKey,
                rightKey,
                kind,
                EqualityComparer<object>.Default,
                CancellationToken.None).ToArrayAsync();

            await Assert.That(actual.Length).IsEqualTo(expected.Length);
            for (var index = 0; index < expected.Length; index++)
            {
                await Assert.That(ReferenceEquals(actual[index].Left, expected[index].Left)).IsTrue();
                await Assert.That(ReferenceEquals(actual[index].Right, expected[index].Right)).IsTrue();
            }
        }
    }

    /// <summary>Checks the relationship between existence and pair semantics with repeated and null keys.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ExistenceMatchesIndexedPairs()
    {
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var left = MakeRows([1, null, 1, -1]);
        var right = MakeRows([null, 1, 1]);
        Func<Row, object> key = static row => row["key"]!;
        var semi = await Stream(left).SemiJoin(Stream(right), key, key, null, operation.Token).ToArrayAsync(consumer.Token);
        var anti = await Stream(left).AntiJoin(Stream(right), key, key, null, operation.Token).ToArrayAsync(consumer.Token);
        var inner = await Stream(left).InnerHashJoin(Stream(right), key, key, static (row, _) => row, null, operation.Token).ToArrayAsync(consumer.Token);
        var pairs = await SqlIndexedJoin.Execute(
            Stream<object>(left),
            Stream(right),
            static row => ((Row)row)["key"]!,
            key,
            "INNER",
            EqualityComparer<object>.Default,
            CancellationToken.None).ToArrayAsync();
        const int secondMatch = 2;
        const int unmatched = 3;
        await Assert.That(semi.SequenceEqual([left[0], left[secondMatch]])).IsTrue();
        await Assert.That(anti.SequenceEqual([left[1], left[unmatched]])).IsTrue();
        await Assert.That(pairs.Length).IsEqualTo(inner.Length);
        for (var index = 0; index < pairs.Length; index++)
        {
            await Assert.That(ReferenceEquals(pairs[index].Left, inner[index])).IsTrue();
        }
    }

    /// <summary>Streams an input without introducing SQL engine behavior.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="rows">Rows in encounter order.</param>
    /// <returns>Asynchronous input.</returns>
    private static async IAsyncEnumerable<T> Stream<T>(IEnumerable<T> rows)
    {
        await Task.CompletedTask;
        foreach (var row in rows)
        {
            yield return row;
        }
    }

    /// <summary>Creates one distinguishable row per key.</summary>
    /// <param name="keys">Input keys.</param>
    /// <returns>Rows in encounter order.</returns>
    private static Row[] MakeRows(int?[] keys)
    {
        var rows = new Row[keys.Length];
        for (var index = 0; index < keys.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { ["key"] = keys[index], ["id"] = index };
        }

        return rows;
    }
}
