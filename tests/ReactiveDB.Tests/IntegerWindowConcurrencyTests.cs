// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks overlapping asynchronous window enumerations retain independent state.</summary>
public sealed class IntegerWindowConcurrencyTests
{
    /// <summary>Third logical value.</summary>
    private const int Three = 3;

    /// <summary>Fourth logical value.</summary>
    private const int Four = 4;

    /// <summary>Shared query supports overlapping progress at different speeds and subsequent replay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InterleavedEnumerationsAreIndependentAndRepeatable()
    {
        var query = Batches().WindowsAsync(1, 1, CancellationToken.None);
        var expected = await query.ToArrayAsync();
        await using var first = query.GetAsyncEnumerator();
        await using var second = query.GetAsyncEnumerator();
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current).IsEqualTo(expected[0]);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current).IsEqualTo(expected[1]);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(await second.MoveNextAsync()).IsTrue();
            await Assert.That(second.Current).IsEqualTo(expected[index]);
        }

        await Assert.That(await second.MoveNextAsync()).IsFalse();
        const int consumed = 2;
        for (var index = consumed; index < expected.Length; index++)
        {
            await Assert.That(await first.MoveNextAsync()).IsTrue();
            await Assert.That(first.Current).IsEqualTo(expected[index]);
        }

        await Assert.That(await first.MoveNextAsync()).IsFalse();
        var replayed = await query.ToArrayAsync();
        await Assert.That(replayed.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(replayed[index]).IsEqualTo(expected[index]);
        }
    }

    /// <summary>Cancellation of one consumer does not invalidate another consumer or future replay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConsumerCancellationDoesNotLeakIntoOtherEnumerations()
    {
        var query = Batches().WindowsAsync(1, 1, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await using var canceled = query.GetAsyncEnumerator(cancellation.Token);
        await using var live = query.GetAsyncEnumerator();
        await Assert.That(await canceled.MoveNextAsync()).IsTrue();
        await Assert.That(await live.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await canceled.MoveNextAsync()).Throws<OperationCanceledException>();
        var count = 1;
        while (await live.MoveNextAsync())
        {
            count++;
        }

        await Assert.That(count).IsEqualTo(Four);
        var replayed = await query.ToArrayAsync();
        await Assert.That(replayed.Length).IsEqualTo(Four);
    }

    /// <summary>Creates fresh borrowed storage per enumeration with asynchronous source suspension.</summary>
    /// <returns>Two ordered integer batches.</returns>
    private static async IAsyncEnumerable<IntegerBatch> Batches()
    {
        const int two = 2;
        var first = new int[two];
        var second = new int[two];
        first[0] = 1;
        first[1] = two;
        second[0] = Three;
        second[1] = Four;
        await Task.Yield();
        yield return new(first, null, null);
        await Task.Yield();
        yield return new(second, null, null);
    }
}
