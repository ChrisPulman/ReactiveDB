// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies cancellation across the ownership boundary of managed Arrow exports.</summary>
public sealed class ArrowExportCancellationTests
{
    /// <summary>Space for an independent single-row IPC stream.</summary>
    private const int ByteBudget = 4096;

    /// <summary>Stops before renting the first output buffer.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PreCanceledExportNeverRents()
    {
        using var pool = new ArrowCountingPool();
        var source = CreateSource();
        await Assert.That(async () => await ArrowIpc.ExportBatchesAsync(source, 1, ByteBudget, pool, new(true)).FirstAsync()).Throws<OperationCanceledException>();
        await Assert.That(pool.Rentals).IsEqualTo(0);
    }

    /// <summary>Canceling a blocked request preserves the retained IPC bytes until their consumer releases them.</summary>
    /// <param name="cancelEnumerator">Whether to cancel enumeration or the original export request.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task CancelWhileRetained(bool cancelEnumerator)
    {
        const int timeoutSeconds = TestHangGuard.Seconds;
        using var pool = new ArrowCountingPool();
        using var request = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var export = ArrowIpc.ExportBatchesAsync(CreateSource(), 1, ByteBudget, pool, request.Token);
        await using var iterator = export.GetAsyncEnumerator(enumeration.Token);
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        using (var retained = iterator.Current.Retain())
        {
            iterator.Current.Dispose();
            var expected = retained.Memory.ToArray();
            var pending = iterator.MoveNextAsync().AsTask();
            await Assert.That(pending.IsCompleted).IsFalse();
            await (cancelEnumerator ? enumeration : request).CancelAsync();
            await Assert.That(async () => await pending.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds))).Throws<OperationCanceledException>();
            await Assert.That(pool.Rentals).IsEqualTo(1);
            await Assert.That(pool.Releases).IsEqualTo(0);
            await Assert.That(retained.Memory.Span.SequenceEqual(expected)).IsTrue();
        }

        await Assert.That(pool.Releases).IsEqualTo(1);
        await Assert.That(pool.Outstanding).IsEqualTo(0);
    }

    /// <summary>Creates enough rows to require a second lease.</summary>
    /// <returns>A two-row integer batch.</returns>
    private static ArrowManagedBatch CreateSource()
    {
        const int rows = 2;
        return new([new("value", false, sizeof(int), true, false)], [[0, 1]], 0, rows);
    }
}
