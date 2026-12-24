// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises percentage operators across pooled block boundaries.</summary>
public sealed class PercentageBufferTests
{
    /// <summary>Checks page count against full cardinality while skipping discarded inputs.</summary>
    /// <param name="offset">Rows excluded from the buffer.</param>
    /// <param name="expected">Available rows capped at the requested size.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 512)]
    [Arguments(255, 512)]
    [Arguments(256, 512)]
    [Arguments(513, 512)]
    [Arguments(514, 511)]
    [Arguments(1024, 1)]
    [Arguments(1025, 0)]
    [Arguments(int.MaxValue, 0)]
    public async Task SuffixOnly(int offset, int expected)
    {
        var sql = $"SELECT i FROM range(1025) t(i) LIMIT 50% OFFSET {offset}";
        var rows = new Database().Current.QuerySql(sql, CancellationToken.None);
        var index = 0;
        await foreach (var row in rows)
        {
            await Assert.That(row["i"]).IsEqualTo((long)offset + index);
            index++;
        }

        await Assert.That(index).IsEqualTo(expected);
    }

    /// <summary>Uses an independent contiguous shuffle to check reads after a whole block is retired.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShuffledSuffix()
    {
        const int size = 1024;
        const int seed = 42;
        const int selected = 768;
        const string sql = "SELECT i FROM range(1024) t(i) USING SAMPLE 75% (reservoir, 42)";
        var original = new int[size];
        for (var i = 0; i < size; i++)
        {
            original[i] = i;
        }

        var random = new SqlSampleRandom(seed);
        var rows = new Database().Current.QuerySql(sql, CancellationToken.None);
        var index = 0;
        await foreach (var row in rows)
        {
            var pick = index + (int)random.Below(size - index);
            await Assert.That(row["i"]).IsEqualTo((long)original[pick]);
            original[pick] = original[index];
            index++;
        }

        await Assert.That(index).IsEqualTo(selected);
    }

    /// <summary>Two enumerations own independent buffers, even when the first is abandoned.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlyDisposal()
    {
        const int expected = 512;
        const string sql = "SELECT i FROM range(1024) t(i) LIMIT 50%";
        var snapshot = new Database().Current;
        await using var second = snapshot.QuerySql(sql, CancellationToken.None).GetAsyncEnumerator();
        await using (var first = snapshot.QuerySql(sql, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await first.MoveNextAsync()).IsTrue();
            await Assert.That(await second.MoveNextAsync()).IsTrue();
        }

        await Assert.That(await snapshot.QuerySql(sql, CancellationToken.None).CountAsync()).IsEqualTo(expected);
        var seen = 1;
        while (await second.MoveNextAsync())
        {
            await Assert.That(second.Current["i"]).IsEqualTo((long)seen);
            seen++;
        }

        await Assert.That(seen).IsEqualTo(expected);
    }
}
