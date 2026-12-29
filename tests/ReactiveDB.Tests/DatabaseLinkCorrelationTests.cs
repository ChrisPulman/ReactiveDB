// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact reply correlation and bounded abandoned command lifetimes.</summary>
public sealed class DatabaseLinkCorrelationTests
{
    /// <summary>Commands permitted without an answer on one connection.</summary>
    private const int MaximumCommands = 32;

    /// <summary>Seconds retained for an abandoned command's late answer.</summary>
    private const int AbandonmentTimeoutSeconds = 100;

    /// <summary>Operation expected to remain pending until a test supplies a reply.</summary>
    private const string PendingOperation = "pending";

    /// <summary>Unknown command and subscription identifiers are protocol failures.</summary>
    /// <param name="id">Unissued identifier.</param>
    /// <param name="kindCode">Response kind.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(200, (byte)DatabaseLinkKind.Result)]
    [Arguments(201, (byte)DatabaseLinkKind.Update)]
    [Arguments(201, (byte)DatabaseLinkKind.Completed)]
    public async Task RejectsUnissuedReply(int id, byte kindCode)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
        await using var stream = new ControlledLinkStream();
        await using var client = await stream.OpenAsync(deadline.Token);
        var command = client.ExecuteAsync(PendingOperation, deadline.Token);
        var request = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        var kind = (DatabaseLinkKind)kindCode;
        var payload = kind == DatabaseLinkKind.Completed ? ReadOnlyMemory<byte>.Empty : "[]"u8.ToArray();
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, kind, id, kind == DatabaseLinkKind.Update ? 1 : 0, payload, deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        await Assert.That(async () => await command).Throws<InvalidDataException>();
        await Assert.That(async () => await client.Completion.WaitAsync(deadline.Token)).Throws<InvalidDataException>();
    }

    /// <summary>A second terminal answer cannot reuse an already completed command.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsDuplicateCommandReply()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
        await using var stream = new ControlledLinkStream();
        await using var client = await stream.OpenAsync(deadline.Token);
        var command = client.ExecuteAsync("once", deadline.Token);
        var request = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        _ = await command;
        var pending = client.ExecuteAsync(PendingOperation, deadline.Token);
        var next = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, next.Id, 0, "ok"u8.ToArray(), deadline.Token);
        await Assert.That(async () => await pending).Throws<InvalidDataException>();
        await Assert.That(async () => await client.Completion.WaitAsync(deadline.Token)).Throws<InvalidDataException>();
    }

    /// <summary>Exhausting subscription identifiers leaves the writer available for commands.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task SubscriptionIdExhaustionReleasesWriter()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
        await using var stream = new ControlledLinkStream();
        await using var client = await OpenAsync(stream, TimeProvider.System, deadline.Token, int.MaxValue);
        await using var watch = client.WatchQueryAsync("rows", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(async () => await watch.MoveNextAsync()).Throws<InvalidOperationException>();

        var command = client.ExecuteAsync(PendingOperation, deadline.Token);
        var request = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await Assert.That(request.Kind).IsEqualTo(DatabaseLinkKind.Execute);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        await Assert.That(await command).IsEquivalentTo("ok"u8.ToArray());
    }

    /// <summary>An ended watch can receive late subscription frames but cannot receive a command result.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CommandResultToEndedSubscriptionFaultsConnection()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
        await using var stream = new ControlledLinkStream();
        await using var client = await stream.OpenAsync(deadline.Token);
        await using var watch = client.WatchQueryAsync("rows", deadline.Token).GetAsyncEnumerator(deadline.Token);
        var observing = watch.MoveNextAsync().AsTask();
        var subscription = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Completed, subscription.Id, 0, ReadOnlyMemory<byte>.Empty, deadline.Token);
        await Assert.That(await observing).IsFalse();
        _ = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);

        var command = client.ExecuteAsync(PendingOperation, deadline.Token);
        var request = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, subscription.Id, 0, "ignored"u8.ToArray(), deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        await Assert.That(async () => await command).Throws<InvalidDataException>();
    }

    /// <summary>A failed write cancels a read whose transport disposal is silent, plus every queue and active request.</summary>
    /// <param name="transportDisposed">Whether the failed write reports an already disposed transport.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FailedWriteEndsAllWaiters(bool transportDisposed)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
        await using var stream = new ControlledLinkStream { IsDisposalSilent = true };
        await using var client = await stream.OpenAsync(deadline.Token);
        var firstCommand = client.ExecuteAsync("first", deadline.Token);
        var firstRequest = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        var commands = new List<Task<byte[]>>();
        for (var index = 1; index < MaximumCommands - 1; index++)
        {
            commands.Add(client.ExecuteAsync(PendingOperation, deadline.Token));
            _ = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        }

        await using var watch = client.WatchQueryAsync("rows", deadline.Token).GetAsyncEnumerator(deadline.Token);
        var observation = watch.MoveNextAsync().AsTask();
        _ = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        stream.Stall();
        var failingCommand = client.ExecuteAsync("failing", deadline.Token);
        await stream.Waiting.WaitAsync(deadline.Token);
        commands.Add(client.ExecuteAsync("queued", deadline.Token));
        await using var queuedWatch = client.WatchQueryAsync("waiting", deadline.Token).GetAsyncEnumerator(deadline.Token);
        var queuedObservation = queuedWatch.MoveNextAsync().AsTask();
        stream.Fail(transportDisposed ? new ObjectDisposedException(nameof(ControlledLinkStream)) : new IOException("write failed"));
        await Assert.That(async () => await failingCommand.WaitAsync(deadline.Token)).Throws<IOException>();
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, firstRequest.Id, 0, "ignored"u8.ToArray(), deadline.Token);
        await Assert.That(async () => await firstCommand.WaitAsync(deadline.Token)).Throws<IOException>();
        await Assert.That(async () => await client.Completion.WaitAsync(deadline.Token)).Throws<IOException>();
        foreach (var command in commands)
        {
            await Assert.That(async () => await command.WaitAsync(deadline.Token)).Throws<IOException>();
        }

        await Assert.That(async () => await observation.WaitAsync(deadline.Token)).Throws<IOException>();
        await Assert.That(async () => await queuedObservation.WaitAsync(deadline.Token)).Throws<IOException>();
    }

    /// <summary>Unanswered abandoned commands expire even while a peer can continue sending valid traffic.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AbandonedCommandHasFiniteLifetime()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
        using var caller = new CancellationTokenSource();
        var clock = new DeadlineClock();
        await using var stream = new ControlledLinkStream { IsDisposalSilent = true };
        await using var client = await OpenAsync(stream, clock, deadline.Token);
        var command = client.ExecuteAsync("abandoned", caller.Token);
        _ = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await caller.CancelAsync();
        var canceled = await Assert.That(async () => await command).Throws<OperationCanceledException>();
        await Assert.That(canceled!.Message).Contains("may have completed");
        await Assert.That(clock.TimerCount).IsEqualTo(1);
        clock.Advance(TimeSpan.FromSeconds(AbandonmentTimeoutSeconds));
        await Assert.That(async () => await client.Completion.WaitAsync(deadline.Token)).Throws<IOException>();
        await Assert.That(async () => await client.ExecuteAsync("later", deadline.Token)).Throws<IOException>();
    }

    /// <summary>A late answer releases an abandoned reservation and prevents its deadline from ending a healthy connection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task LateAnswerRetiresAbandonmentDeadline()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TestHangGuard.Seconds));
        using var caller = new CancellationTokenSource();
        var clock = new DeadlineClock();
        await using var stream = new ControlledLinkStream();
        await using var client = await OpenAsync(stream, clock, deadline.Token);
        var abandoned = client.ExecuteAsync("abandoned", caller.Token);
        var request = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await caller.CancelAsync();
        await Assert.That(async () => await abandoned).Throws<OperationCanceledException>();
        await Assert.That(clock.TimerCount).IsEqualTo(1);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "late"u8.ToArray(), deadline.Token);
        await CompleteCommandAsync();
        clock.Advance(TimeSpan.FromSeconds(AbandonmentTimeoutSeconds));
        await CompleteCommandAsync();

        async Task CompleteCommandAsync()
        {
            var command = client.ExecuteAsync("barrier", deadline.Token);
            var pending = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
            await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, pending.Id, 0, "ok"u8.ToArray(), deadline.Token);
            await Assert.That(await command).IsEquivalentTo("ok"u8.ToArray());
        }
    }

    /// <summary>Negotiates a client with a controlled clock.</summary>
    /// <param name="stream">Controlled transport and its peer.</param>
    /// <param name="clock">Clock to advance in the test.</param>
    /// <param name="cancellationToken">Test deadline.</param>
    /// <param name="lastSubscriptionId">Last issued identifier in the fixture.</param>
    /// <returns>The open client.</returns>
    private static async Task<DatabaseLinkClient> OpenAsync(ControlledLinkStream stream, TimeProvider clock, CancellationToken cancellationToken, int lastSubscriptionId = -1)
    {
        var opening = DatabaseLinkClient.OpenReactiveAsync(stream, TimeSpan.FromDays(1), TimeSpan.FromDays(1), cancellationToken, clock, lastSubscriptionId);
        _ = await DatabaseLinkFrame.ReadAsync(stream.PeerInput, DatabaseLinkFrame.MaximumRequestLength, cancellationToken);
        byte[] accepted = [0, 1];
        await DatabaseLinkFrame.WriteAsync(stream.PeerOutput, accepted, cancellationToken);
        return await opening;
    }

    /// <summary>Provides explicit timer advancement without sleeping or retrying.</summary>
    internal sealed class DeadlineClock : TimeProvider
    {
        /// <summary>Registered timers; creation and advancement run on the test's execution path.</summary>
        private readonly List<DeadlineTimer> _timers = [];

        /// <summary>Signals that a test deadline is armed.</summary>
        private readonly TaskCompletionSource _registered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets a signal that the first timer has been created.</summary>
        internal Task TimerRegistered => _registered.Task;

        /// <summary>Gets the number of timers registered on this clock.</summary>
        internal int TimerCount
        {
            get
            {
                lock (_timers)
                {
                    return _timers.Count;
                }
            }
        }

        /// <inheritdoc/>
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new DeadlineTimer(callback, state, dueTime);
            lock (_timers)
            {
                _timers.Add(timer);
            }

            _ = _registered.TrySetResult();
            return timer;
        }

        /// <summary>Fires timers due during this advance.</summary>
        /// <param name="elapsed">Elapsed test time.</param>
        internal void Advance(TimeSpan elapsed)
        {
            DeadlineTimer[] timers;
            lock (_timers)
            {
                timers = [.. _timers];
            }

            foreach (var timer in timers)
            {
                timer.Advance(elapsed);
            }
        }
    }

    /// <summary>A manually fired one-shot timer used by the abandonment deadline.</summary>
    /// <param name="callback">Timer callback.</param>
    /// <param name="state">Callback state.</param>
    /// <param name="dueTime">Initial delay.</param>
    private sealed class DeadlineTimer(TimerCallback callback, object? state, TimeSpan dueTime) : ITimer
    {
        /// <summary>Remaining delay, with infinite denoting a disposed or fired timer.</summary>
        private TimeSpan _remaining = dueTime;

        /// <inheritdoc/>
        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            _remaining = dueTime;
            return true;
        }

        /// <inheritdoc/>
        public void Dispose() => _remaining = Timeout.InfiniteTimeSpan;

        /// <inheritdoc/>
        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }

        /// <summary>Runs a due callback once.</summary>
        /// <param name="elapsed">Elapsed test time.</param>
        internal void Advance(TimeSpan elapsed)
        {
            if (_remaining == Timeout.InfiniteTimeSpan)
            {
                return;
            }

            _remaining -= elapsed;
            if (_remaining > TimeSpan.Zero)
            {
                return;
            }

            Dispose();
            callback(state);
        }
    }
}
