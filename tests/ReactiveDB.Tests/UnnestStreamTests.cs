// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Checks typed and SQL list subscription lifetimes.</summary>
public sealed class UnnestStreamTests
{
    /// <summary>Replays nullable values and restarts positions per row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Replay()
    {
        const int second = 2;
        const int count = 3;
        using var query = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        int?[]?[] data = [null, [], [1, null], [second]];
        var stream = data.ToAsyncEnumerable().Unnest(static row => row, query.Token);
        var signal = stream.ToSignal(reader.Token);
        var rows = await signal.CollectArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That(rows[1].Position).IsEqualTo(second);
        await Assert.That(rows[1].Value).IsNull();
        await Assert.That(rows[second].Position).IsEqualTo(1);
        await Assert.That((await signal.CollectArrayAsync())[second].Value).IsEqualTo(second);
        await Assert.That((await stream.FirstAsync(reader.Token)).Value).IsEqualTo(1);
    }

    /// <summary>Checks early disposal and complete consumption with linked cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadWithLinkedTokens()
    {
        using var query = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var stream = new Database().Current.QuerySql("SELECT unnest([1, 2]) AS n", query.Token);
        var first = await stream.FirstAsync(reader.Token);
        await Assert.That(first["n"]).IsEqualTo(1);
        const int expected = 2;
        await Assert.That(await stream.CountAsync(reader.Token)).IsEqualTo(expected);
    }
}
