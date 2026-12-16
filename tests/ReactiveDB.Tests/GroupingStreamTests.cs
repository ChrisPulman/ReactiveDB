// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests independent per-set state and replay for typed rows.</summary>
public sealed class GroupingStreamTests
{
    /// <summary>Number of repeated groups.</summary>
    private const int Two = 2;

    /// <summary>Checks key equality, independent subtotals, selector copying and a grand total.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MultipleLevels()
    {
        using var query = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        string[] data = ["Ax", "ax", "Ay"];
        var input = data.ToAsyncEnumerable();
        Func<string, string>?[] keys = [static row => row, static row => row[..1], null];
        var stream = input.AggregateBySets(keys, static () => 0, static (count, _) => count + 1, StringComparer.OrdinalIgnoreCase, query.Token);
        keys[0] = null;
        (int SetIndex, string? Key, int Value)[] expected = [(0, "Ax", Two), (0, "Ay", 1), (1, "A", data.Length), (Two, null, data.Length)];
        for (var pass = 0; pass < Two; pass++)
        {
            var actual = await stream.ToArrayAsync(consumer.Token);
            await Assert.That(actual.Length).IsEqualTo(expected.Length);
            for (var index = 0; index < expected.Length; index++)
            {
                await Assert.That(actual[index]).IsEqualTo(expected[index]);
            }
        }
    }

    /// <summary>Returns every grand total on empty input with an independent seed.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyInput()
    {
        Func<int, int>?[] selectors = [null, static row => row, null];
        var stream = AsyncEnumerable.Empty<int>().AggregateBySets(selectors, static () => new List<int>(), static (state, _) => state, null, CancellationToken.None);
        var result = await stream.ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(Two);
        await Assert.That(result[1].SetIndex).IsEqualTo(Two);
        await Assert.That(ReferenceEquals(result[0].Value, result[1].Value)).IsFalse();
    }
}
