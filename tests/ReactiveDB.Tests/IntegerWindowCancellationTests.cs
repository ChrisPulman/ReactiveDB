// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation throughout asynchronous integer windows.</summary>
public sealed class IntegerWindowCancellationTests
{
    /// <summary>Second input value.</summary>
    private const int Two = 2;

    /// <summary>Third input value.</summary>
    private const int Three = 3;

    /// <summary>Fourth input value and source row count.</summary>
    private const int Four = 4;

    /// <summary>One physical batch with multiple logical rows.</summary>
    private static readonly int[] Values = [1, Two, Three, Four];

    /// <summary>Either pre-canceled token stops before the source starts.</summary>
    /// <param name="cancelOperation">Whether to cancel the operation token instead of the consumer token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PreCanceledTokensDoNotStartSource(bool cancelOperation)
    {
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await (cancelOperation ? operation : consumer).CancelAsync();
        var started = false;
        var source = Batches(_ => started = true, static () => { });
        var windows = source.WindowsAsync(0, 0, operation.Token);
        await using var enumerator = windows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(started).IsFalse();
    }

    /// <summary>Either linked token reaches the source and cancels between rows of one batch.</summary>
    /// <param name="cancelOperation">Whether to cancel the operation token instead of the consumer token.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LinkedTokensCancelWithinBatch(bool cancelOperation)
    {
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var observed = CancellationToken.None;
        var disposed = false;
        var source = Batches(token => observed = token, () => disposed = true);
        var windows = source.WindowsAsync(0, 0, operation.Token);
        await using var enumerator = windows.GetAsyncEnumerator(consumer.Token);
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(observed.CanBeCanceled).IsTrue();
        await (cancelOperation ? operation : consumer).CancelAsync();
        await Assert.That(observed.IsCancellationRequested).IsTrue();
        await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(disposed).IsTrue();
    }

    /// <summary>Cancellation after source exhaustion stops the remaining tail outputs.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CancellationStopsTailDrain()
    {
        using var operation = new CancellationTokenSource();
        var disposed = false;
        var source = Batches(static _ => { }, () => disposed = true);
        var windows = source.WindowsAsync(0, Four, operation.Token);
        await using var enumerator = windows.GetAsyncEnumerator();
        await Assert.That(await enumerator.MoveNextAsync()).IsTrue();
        await Assert.That(disposed).IsTrue();
        await Assert.That(enumerator.Current.RowCount).IsEqualTo(Four);
        await operation.CancelAsync();
        await Assert.That(async () => await enumerator.MoveNextAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Natural exhaustion drains lookahead with separate operation and consumer tokens.</summary>
    /// <returns>The asynchronous test task.</returns>
    [Test]
    public async Task LinkedTokensDrainTail()
    {
        using var operation = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var disposed = false;
        var observed = CancellationToken.None;
        var source = Batches(token => observed = token, () => disposed = true);
        var windows = source.WindowsAsync(0, Four, operation.Token);
        await using var cursor = windows.GetAsyncEnumerator(consumer.Token);
        var count = 0;
        while (await cursor.MoveNextAsync())
        {
            count++;
        }

        await Assert.That(count).IsEqualTo(Values.Length);
        await Assert.That(observed.CanBeCanceled).IsTrue();
        await Assert.That(disposed).IsTrue();
    }

    /// <summary>Supplies one batch and records the token and source disposal.</summary>
    /// <param name="onStart">Receives the token used to enumerate the source.</param>
    /// <param name="onDispose">Called when source enumeration ends.</param>
    /// <param name="token">Cancellation token supplied by the window iterator.</param>
    /// <returns>The asynchronous batch sequence.</returns>
    private static async IAsyncEnumerable<IntegerBatch> Batches(
        Action<CancellationToken> onStart,
        Action onDispose,
        [EnumeratorCancellation] CancellationToken token = default)
    {
        onStart(token);
        try
        {
            yield return new IntegerBatch(Values, null, null);
            await Task.Yield();
        }
        finally
        {
            onDispose();
        }
    }
}
