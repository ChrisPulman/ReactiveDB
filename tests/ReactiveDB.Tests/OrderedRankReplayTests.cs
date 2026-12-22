// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent executions of frame-local ordered ranking.</summary>
public sealed class OrderedRankReplayTests
{
    /// <summary>Ascending ranks for each row's current and preceding row.</summary>
    private static readonly long[] AscendingRanks = [1, 1, 1, 2];

    /// <summary>Descending ranks for the same frames.</summary>
    private static readonly long[] DescendingRanks = [1, 2, 1, 1];

    /// <summary>Concurrent readers and a later replay retain their own frame state.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcurrentReadersAndReplayAreIndependent()
    {
        const string input = " FROM (VALUES (1, 3), (2, 1), (3, 1), (4, 4)) t(id, v) ORDER BY id";
        const string window = " OVER (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW) AS position";
        const string ascending = $"SELECT id, RANK(ORDER BY v){window}{input}";
        const string descending = $"SELECT id, RANK(ORDER BY v DESC){window}{input}";
        var snapshot = new Database().Current;
        var query = snapshot.QuerySql(ascending, CancellationToken.None);
        var other = snapshot.QuerySql(descending, CancellationToken.None);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<IReadOnlyDictionary<string, object?>[]> ReadAsync(bool reverse)
        {
            await start.Task;
            return await (reverse ? other : query).ToArrayAsync();
        }

        var first = Task.Run(() => ReadAsync(false));
        var second = Task.Run(() => ReadAsync(false));
        var different = Task.Run(() => ReadAsync(true));
        start.SetResult();
        var results = await Task.WhenAll(first, second, different);
        var replay = await query.ToArrayAsync();

        await CheckAsync(results[0], AscendingRanks);
        await CheckAsync(results[1], AscendingRanks);
        await CheckAsync(results[2], DescendingRanks);
        await CheckAsync(replay, AscendingRanks);
        await Assert.That(ReferenceEquals(results[0][0], results[1][0])).IsFalse();
        await Assert.That(ReferenceEquals(results[0][0], replay[0])).IsFalse();
    }

    /// <summary>Checks the ordered frame result for every input row.</summary>
    /// <param name="rows">Rows in identifier order.</param>
    /// <param name="expected">Expected ranks.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(IReadOnlyDictionary<string, object?>[] rows, long[] expected)
    {
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(index + 1);
            await Assert.That(rows[index]["position"]).IsEqualTo(expected[index]);
        }
    }
}
