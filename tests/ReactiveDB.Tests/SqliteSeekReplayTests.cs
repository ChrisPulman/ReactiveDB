// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and replay of SQLite index seeks.</summary>
public sealed class SqliteSeekReplayTests
{
    /// <summary>Mixed-direction index in the seek fixture.</summary>
    private const string IndexName = "ix_mix";

    /// <summary>Number of records sharing the selected first key.</summary>
    private const int MatchCount = 10;

    /// <summary>Number of values in a physical index record.</summary>
    private const int ColumnCount = 3;

    /// <summary>Number of records consumed before stopping a cursor.</summary>
    private const int EarlyCount = 3;

    /// <summary>Checks cancellation through the operation token before and during enumeration.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OperationTokenCancelsSeek()
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        await using (var cancelled = snapshot.SeekIndexAsync(IndexName, [0L], new(true)).GetAsyncEnumerator())
        {
            await Assert.That(async () => await cancelled.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        using var operation = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await using (var cursor = snapshot.SeekIndexAsync(IndexName, [0L], operation.Token).GetAsyncEnumerator(enumeration.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await operation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(enumeration.IsCancellationRequested).IsFalse();
        var replay = await Collect(snapshot.SeekIndexAsync(IndexName, [0L], CancellationToken.None));
        await Assert.That(replay.Count).IsEqualTo(MatchCount);
    }

    /// <summary>Checks enumeration cancellation independently and reuses the same seek afterward.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EnumeratorTokenCancelsSeekAndCanReplay()
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        using var operation = new CancellationTokenSource();
        var source = snapshot.SeekIndexAsync(IndexName, [0L], operation.Token);
        var expected = await Collect(source);
        await Assert.That(expected.Count).IsEqualTo(MatchCount);

        await using (var cancelled = source.GetAsyncEnumerator(new(true)))
        {
            await Assert.That(async () => await cancelled.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        using var enumeration = new CancellationTokenSource();
        await using (var cursor = source.GetAsyncEnumerator(enumeration.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await enumeration.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(operation.IsCancellationRequested).IsFalse();
        await AssertRowsEqual(expected, await Collect(source));
    }

    /// <summary>Disposes a partial cursor and verifies complete, ordered replay of its source.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EarlyStopDoesNotChangeReplay()
    {
        await using var stream = new MemoryStream(SqliteSeekFixture.Data());
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var source = snapshot.SeekIndexAsync(IndexName, [0L], CancellationToken.None);
        var firstRows = new List<IReadOnlyList<object?>>();
        await using (var cursor = source.GetAsyncEnumerator())
        {
            for (var i = 0; i < EarlyCount; i++)
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                firstRows.Add(cursor.Current);
            }
        }

        var replay = await Collect(source);
        await Assert.That(replay.Count).IsEqualTo(MatchCount);
        for (var i = 0; i < replay.Count; i++)
        {
            await Assert.That(replay[i].Count).IsEqualTo(ColumnCount);
            await Assert.That(replay[i][0]).IsEqualTo(0L);
        }

        await AssertRowsEqual(firstRows, replay.GetRange(0, EarlyCount));
        await AssertRowsEqual(replay, await Collect(source));
    }

    /// <summary>Collects physical index records.</summary>
    /// <param name="source">The seek to enumerate.</param>
    /// <returns>Records in index order.</returns>
    private static async Task<List<IReadOnlyList<object?>>> Collect(IAsyncEnumerable<IReadOnlyList<object?>> source)
    {
        var result = new List<IReadOnlyList<object?>>();
        await foreach (var row in source)
        {
            result.Add(row);
        }

        return result;
    }

    /// <summary>Compares all physical values in order.</summary>
    /// <param name="expected">Expected records.</param>
    /// <param name="actual">Actual records.</param>
    /// <returns>Completion.</returns>
    private static async Task AssertRowsEqual(List<IReadOnlyList<object?>> expected, List<IReadOnlyList<object?>> actual)
    {
        await Assert.That(actual.Count).IsEqualTo(expected.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            await Assert.That(actual[i].Count).IsEqualTo(expected[i].Count);
            for (var j = 0; j < expected[i].Count; j++)
            {
                await Assert.That(actual[i][j]).IsEqualTo(expected[i][j]);
            }
        }
    }
}
