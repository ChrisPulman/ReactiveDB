// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Shares a single scheduling budget across recovered tables, references and rows.</summary>
/// <param name="onBatch">Optional observer at a batch boundary.</param>
/// <param name="token">Recovery cancellation.</param>
internal sealed class RelationRecoveryWork(Action? onBatch, CancellationToken token)
{
    /// <summary>Maximum work units per batch.</summary>
    private const int BatchSize = 256;

    /// <summary>Budget for the current batch, including the next work unit.</summary>
    private int _remaining = BatchSize;

    /// <summary>Checks cancellation and accounts for one work unit.</summary>
    /// <returns>Whether to yield before processing the work unit.</returns>
    internal bool Advance()
    {
        token.ThrowIfCancellationRequested();
        _remaining--;
        return _remaining < 0;
    }

    /// <summary>Checks cancellation and yields if the next catalog entry starts a new batch.</summary>
    /// <returns>Completion of the checkpoint.</returns>
    internal ValueTask CheckpointAsync() => Advance() ? YieldAsync() : ValueTask.CompletedTask;

    /// <summary>Yields at a batch boundary without capturing a scheduling context.</summary>
    /// <returns>Completion of the yield and cancellation check.</returns>
    internal async ValueTask YieldAsync()
    {
        _remaining = BatchSize - 1;
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        onBatch?.Invoke();
        token.ThrowIfCancellationRequested();
    }
}
