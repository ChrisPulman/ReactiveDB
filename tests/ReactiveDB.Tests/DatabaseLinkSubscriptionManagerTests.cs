// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace ReactiveDB.Tests;

/// <summary>Verifies shared evaluation, replay, bounded delivery, and source lifetime.</summary>
public sealed class DatabaseLinkSubscriptionManagerTests
{
    /// <summary>Bounded test lifetime in seconds.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Final source version in the slow-reader test.</summary>
    private const int LatestVersion = 100;

    /// <summary>Named operation whose source is shared.</summary>
    private const string OperationName = "items";

    /// <summary>Version published after the initial snapshot.</summary>
    private const int UpdatedVersion = 2;

    /// <summary>Producers and subscribers cannot mutate another watcher's snapshot.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RowsAreIsolated()
    {
        await Assert.That(static () => new DatabaseLinkUpdate(1, null!)).Throws<ArgumentNullException>();
        var rows = "[]"u8.ToArray();
        var update = new DatabaseLinkUpdate(1, rows);
        rows[0] = 0;
        var received = update.Rows.ToArray();
        received[1] = 0;
        await Assert.That(update.Rows.Span.SequenceEqual("[]"u8)).IsTrue();
    }

    /// <summary>Joining watchers receive the current snapshot and share a single source.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SharesSourceAndReplaysCurrentSnapshot()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var manager = new DatabaseLinkSubscriptionManager();
        var source = new ControlledSource();
        await using var first = manager.WatchAsync(OperationName, source.WatchAsync, timeout.Token).GetAsyncEnumerator();
        var firstMove = first.MoveNextAsync().AsTask();
        await source.PublishAsync(1, timeout.Token);
        await Assert.That(await firstMove).IsTrue();
        await using var second = manager.WatchAsync(OperationName, source.WatchAsync, timeout.Token).GetAsyncEnumerator();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(second.Current.Version).IsEqualTo(1L);
        await Assert.That(source.Starts).IsEqualTo(1);
        var firstNext = first.MoveNextAsync().AsTask();
        var secondNext = second.MoveNextAsync().AsTask();
        await source.PublishAsync(UpdatedVersion, timeout.Token);
        await Assert.That(await firstNext).IsTrue();
        await Assert.That(await secondNext).IsTrue();
        await Assert.That(first.Current.Version).IsEqualTo((long)UpdatedVersion);
        await Assert.That(second.Current.Version).IsEqualTo((long)UpdatedVersion);
    }

    /// <summary>A slow reader retains only the most recent pending update.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SlowWatcherReceivesLatestWithoutBlockingSource()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var manager = new DatabaseLinkSubscriptionManager();
        var source = new ControlledSource();
        await using var watcher = manager.WatchAsync(OperationName, source.WatchAsync, timeout.Token).GetAsyncEnumerator();
        var move = watcher.MoveNextAsync().AsTask();
        await source.PublishAsync(1, timeout.Token);
        await Assert.That(await move).IsTrue();
        for (var version = UpdatedVersion; version <= LatestVersion; version++)
        {
            await source.PublishAsync(version, timeout.Token);
        }

        await Assert.That(await watcher.MoveNextAsync()).IsTrue();
        await Assert.That(watcher.Current.Version).IsEqualTo((long)LatestVersion);
    }

    /// <summary>The last departing watcher stops the source and subsequent watchers start afresh.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LastWatcherStopsSourceAndAllowsRestart()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var manager = new DatabaseLinkSubscriptionManager();
        var source = new ControlledSource();
        var watcher = manager.WatchAsync(OperationName, source.WatchAsync, timeout.Token).GetAsyncEnumerator();
        var move = watcher.MoveNextAsync().AsTask();
        await source.PublishAsync(1, timeout.Token);
        await Assert.That(await move).IsTrue();
        await watcher.DisposeAsync();
        await source.Stopped.Task.WaitAsync(timeout.Token);
        var replacement = new ControlledSource();
        await using var next = manager.WatchAsync(OperationName, replacement.WatchAsync, timeout.Token).GetAsyncEnumerator();
        var nextMove = next.MoveNextAsync().AsTask();
        await replacement.PublishAsync(UpdatedVersion, timeout.Token);
        await Assert.That(await nextMove).IsTrue();
        await Assert.That(next.Current.Version).IsEqualTo((long)UpdatedVersion);
        await Assert.That(replacement.Starts).IsEqualTo(1);
    }

    /// <summary>Completing a source ends watchers and evicts its cached value.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CompletedSourceEndsWatchersAndAllowsRestart()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var manager = new DatabaseLinkSubscriptionManager();
        var source = new ControlledSource();
        await using var watcher = manager.WatchAsync(OperationName, source.WatchAsync, timeout.Token).GetAsyncEnumerator();
        var move = watcher.MoveNextAsync().AsTask();
        await source.PublishAsync(1, timeout.Token);
        await Assert.That(await move).IsTrue();
        source.Complete();
        await Assert.That(await watcher.MoveNextAsync()).IsFalse();
        var replacement = new ControlledSource();
        await using var next = manager.WatchAsync(OperationName, replacement.WatchAsync, timeout.Token).GetAsyncEnumerator();
        var nextMove = next.MoveNextAsync().AsTask();
        await replacement.PublishAsync(UpdatedVersion, timeout.Token);
        await Assert.That(await nextMove).IsTrue();
        await Assert.That(next.Current.Version).IsEqualTo((long)UpdatedVersion);
    }

    /// <summary>Source errors reach watchers and do not poison the next subscription.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FailedSourceEndsWatchersAndAllowsRestart()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var manager = new DatabaseLinkSubscriptionManager();
        var source = new ControlledSource();
        await using var watcher = manager.WatchAsync(OperationName, source.WatchAsync, timeout.Token).GetAsyncEnumerator();
        var move = watcher.MoveNextAsync().AsTask();
        await source.PublishAsync(1, timeout.Token);
        await Assert.That(await move).IsTrue();
        source.Fail();
        await Assert.That(async () => await watcher.MoveNextAsync()).Throws<InvalidOperationException>();
        var replacement = new ControlledSource();
        await using var next = manager.WatchAsync(OperationName, replacement.WatchAsync, timeout.Token).GetAsyncEnumerator();
        var nextMove = next.MoveNextAsync().AsTask();
        await replacement.PublishAsync(UpdatedVersion, timeout.Token);
        await Assert.That(await nextMove).IsTrue();
        await Assert.That(next.Current.Version).IsEqualTo((long)UpdatedVersion);
    }

    /// <summary>The method token and the enumerator token each belong to one watcher.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EndsWatcherByMethodOrEnumeratorToken()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var enumeration = new CancellationTokenSource();
        var manager = new DatabaseLinkSubscriptionManager();
        var source = new ControlledSource();
        await using var first = manager.WatchAsync(OperationName, source.WatchAsync, timeout.Token).GetAsyncEnumerator(enumeration.Token);
        await using var second = manager.WatchAsync(OperationName, source.WatchAsync, timeout.Token).GetAsyncEnumerator(CancellationToken.None);
        var firstMove = first.MoveNextAsync().AsTask();
        var secondMove = second.MoveNextAsync().AsTask();
        await enumeration.CancelAsync();
        await Assert.That(async () => await firstMove).Throws<OperationCanceledException>();
        await source.PublishAsync(1, timeout.Token);
        await Assert.That(await secondMove).IsTrue();
        source.Complete();
        await Assert.That(await second.MoveNextAsync()).IsFalse();
        using var other = new CancellationTokenSource();
        var completed = new ControlledSource();
        completed.Complete();
        await using var last = manager.WatchAsync("finite", completed.WatchAsync, timeout.Token).GetAsyncEnumerator(other.Token);
        await Assert.That(await last.MoveNextAsync()).IsFalse();
    }

    /// <summary>A source that yields after its last watcher left is stopped without publishing.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DiscardsUpdateAfterLastWatcherLeft()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        var manager = new DatabaseLinkSubscriptionManager();
        var late = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = manager.WatchAsync(OperationName, _ => YieldLateAsync(), timeout.Token).GetAsyncEnumerator(timeout.Token);
        await Assert.That(await watcher.MoveNextAsync()).IsTrue();
        await watcher.DisposeAsync();
        late.SetResult();
        await stopped.Task.WaitAsync(timeout.Token);

        async IAsyncEnumerable<DatabaseLinkUpdate> YieldLateAsync()
        {
            try
            {
                yield return new(1, []);

                // This query does not notice its cancellation in time.
                await late.Task;
                yield return new(UpdatedVersion, []);
                _ = stopped.TrySetException(new InvalidOperationException("The source kept running."));
            }
            finally
            {
                _ = stopped.TrySetResult();
            }
        }
    }

    /// <summary>Provides an acknowledged update source for deterministic concurrency assertions.</summary>
    private sealed class ControlledSource
    {
        /// <summary>Updates waiting for the producer.</summary>
        private readonly Channel<DatabaseLinkUpdate> _updates = Channel.CreateUnbounded<DatabaseLinkUpdate>();

        /// <summary>Acknowledges that the manager published each yielded update.</summary>
        private readonly Channel<long> _published = Channel.CreateUnbounded<long>();

        /// <summary>Source enumeration count.</summary>
        private int _starts;

        /// <summary>Gets the source enumeration count.</summary>
        internal int Starts => Volatile.Read(ref _starts);

        /// <summary>Gets notification that source enumeration has ended.</summary>
        internal TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Completes the source normally.</summary>
        internal void Complete() => _ = _updates.Writer.TryComplete();

        /// <summary>Completes the source with an expected failure.</summary>
        internal void Fail() => _ = _updates.Writer.TryComplete(new InvalidOperationException("Source failed."));

        /// <summary>Publishes an update and waits for its fan-out.</summary>
        /// <param name="version">Update version.</param>
        /// <param name="token">Test deadline.</param>
        /// <returns>Publication completion.</returns>
        internal async Task PublishAsync(long version, CancellationToken token)
        {
            await _updates.Writer.WriteAsync(new(version, []), token);
            _ = await _published.Reader.ReadAsync(token);
        }

        /// <summary>Produces controlled updates and acknowledges completed publications.</summary>
        /// <param name="token">Shared producer lifetime.</param>
        /// <returns>Controlled update stream.</returns>
        internal async IAsyncEnumerable<DatabaseLinkUpdate> WatchAsync([EnumeratorCancellation] CancellationToken token)
        {
            _ = Interlocked.Increment(ref _starts);
            try
            {
                await foreach (var update in _updates.Reader.ReadAllAsync(token))
                {
                    yield return update;
                    _ = _published.Writer.TryWrite(update.Version);
                }
            }
            finally
            {
                _ = Stopped.TrySetResult();
            }
        }
    }
}
