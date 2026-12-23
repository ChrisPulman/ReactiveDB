// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks early termination and cancellation at the enumeration boundary.</summary>
public sealed class AvroIndexLifetimeTests
{
    /// <summary>Disposing a partial indexed scan releases its block and leaves the source reusable.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AbandoningPartialBlockAllowsAnotherScan()
    {
        await using var stream = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(stream);
        using var request = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var rows = AvroFile.ReadRangeAsync(stream, index, 0, index.RecordCount, request.Token);
        await using (var cursor = rows.GetAsyncEnumerator(consumer.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current["id"]).IsEqualTo(0);
        }

        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.Position).IsEqualTo(index.Blocks[1].Offset);
        var last = await AvroFile.ReadBlockAsync(stream, index, index.Blocks.Count - 1).SingleAsync();
        await Assert.That(last["id"]).IsEqualTo(checked((int)index.RecordCount - 1));
    }
}
