// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;

namespace ReactiveDB.Tests;

/// <summary>Checks that a withdrawn permission stops an update that already waits for a blocked writer.</summary>
public sealed class DatabaseLinkPermissionTests
{
    /// <summary>Deadline for transport tests.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Subscription correlation identifier.</summary>
    private const int SubscriptionId = 7;

    /// <summary>Version of the update that waits for the writer.</summary>
    private const long UpdateVersion = 2;

    /// <summary>Checks for the subscription, its snapshot and the update before it waits.</summary>
    private const int ChecksBeforeWaiting = 3;

    /// <summary>Only a permission that still exists behind the blocked frame lets the update pass.</summary>
    /// <param name="isWithdrawn">Whether access is withdrawn while the update waits.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ChecksPermissionBehindBlockedWriter(bool isWithdrawn)
    {
        using var deadline = Deadline();
        var checks = 0;
        var isAllowed = true;
        var checkedOnce = Signal();
        await using var session = await BlockedSession.StartAsync(
            _ =>
            {
                // The answer is fixed before the test learns of the check, so only a later check can notice the withdrawal.
                var answer = Volatile.Read(ref isAllowed);
                if (Interlocked.Increment(ref checks) == ChecksBeforeWaiting)
                {
                    checkedOnce.SetResult();
                }

                return ValueTask.FromResult(answer);
            },
            deadline.Token);
        await session.Updates.Writer.WriteAsync(new(UpdateVersion, "[1]"u8.ToArray()), deadline.Token);
        await checkedOnce.Task.WaitAsync(deadline.Token);
        Volatile.Write(ref isAllowed, !isWithdrawn);
        session.Stream.Accept();
        await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(DatabaseLinkKind.Pong);
        var next = await session.ReadAsync();
        await Assert.That(next.Id).IsEqualTo(SubscriptionId);
        await Assert.That(next.Kind).IsEqualTo(isWithdrawn ? DatabaseLinkKind.Denied : DatabaseLinkKind.Update);
        await Assert.That(Volatile.Read(ref checks)).IsEqualTo(ChecksBeforeWaiting + 1);
    }

    /// <summary>An answer that was asked for before another frame passed does not count, also when the check was slow.</summary>
    /// <param name="isWithdrawn">Whether access is withdrawn while the slow check runs.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ChecksPermissionAgainAfterSlowCheck(bool isWithdrawn)
    {
        const int slowCheck = ChecksBeforeWaiting + 1;
        const int otherSubscription = slowCheck + 1;
        using var deadline = Deadline();
        var time = new SteppedLinkTime();
        var checks = 0;
        var isAllowed = true;
        var checkedOnce = Signal();
        var asked = Signal();
        var isReaderFree = Signal();
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var session = await BlockedSession.StartAsync(
            async token =>
            {
                switch (Interlocked.Increment(ref checks))
                {
                    case ChecksBeforeWaiting:
                    {
                        checkedOnce.SetResult();
                        return true;
                    }

                    case slowCheck:
                    {
                        asked.SetResult();
                        return await answer.Task.WaitAsync(token);
                    }

                    case otherSubscription:
                    {
                        // It never gets an answer, so it writes nothing.
                        isReaderFree.SetResult();
                        await Task.Delay(Timeout.Infinite, token);
                        return false;
                    }

                    default:
                    {
                        return Volatile.Read(ref isAllowed);
                    }
                }
            },
            deadline.Token,
            time);
        await session.Updates.Writer.WriteAsync(new(UpdateVersion, "[1]"u8.ToArray()), deadline.Token);
        await checkedOnce.Task.WaitAsync(deadline.Token);
        session.Stream.Accept();
        await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(DatabaseLinkKind.Pong);
        await asked.Task.WaitAsync(deadline.Token);
        Volatile.Write(ref isAllowed, !isWithdrawn);
        (await time.NextTimerAsync(deadline.Token)).Fire();
        await session.PingAsync();
        await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(DatabaseLinkKind.Pong);

        // The session reads the next request only after its answer has left the writer.
        await session.SubscribeAsync(SubscriptionId + 1);
        await isReaderFree.Task.WaitAsync(deadline.Token);
        answer.SetResult(true);
        var next = await session.ReadAsync();
        await Assert.That(next.Id).IsEqualTo(SubscriptionId);
        await Assert.That(next.Kind).IsEqualTo(isWithdrawn ? DatabaseLinkKind.Denied : DatabaseLinkKind.Update);
    }

    /// <summary>Each repeated check may keep the writer longer, so the traffic of others cannot hold back the rows forever.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RepeatedSlowChecksKeepWriterLonger()
    {
        int[] holds = [100, 200, 400, 800, 1600, 3200, 3200];
        using var deadline = Deadline();
        var time = new SteppedLinkTime();
        var checks = 0;
        var slow = Channel.CreateUnbounded<TaskCompletionSource<bool>>();
        var checkedOnce = Signal();
        await using var session = await BlockedSession.StartAsync(
            token =>
            {
                var check = Interlocked.Increment(ref checks);
                if (check <= ChecksBeforeWaiting)
                {
                    if (check == ChecksBeforeWaiting)
                    {
                        checkedOnce.SetResult();
                    }

                    return ValueTask.FromResult(true);
                }

                var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _ = slow.Writer.TryWrite(answer);
                return new(answer.Task.WaitAsync(token));
            },
            deadline.Token,
            time);
        await session.Updates.Writer.WriteAsync(new(UpdateVersion, "[1]"u8.ToArray()), deadline.Token);
        await checkedOnce.Task.WaitAsync(deadline.Token);
        session.Stream.Accept();
        await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(DatabaseLinkKind.Pong);
        foreach (var hold in holds)
        {
            var answer = await slow.Reader.ReadAsync(deadline.Token);
            var timer = await time.NextTimerAsync(deadline.Token);
            await Assert.That(timer.DueTime).IsEqualTo(TimeSpan.FromMilliseconds(hold));
            timer.Fire();
            await session.PingAsync();
            await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(DatabaseLinkKind.Pong);
            answer.SetResult(true);
        }

        // No other frame passes this check, so its answer counts.
        (await slow.Reader.ReadAsync(deadline.Token)).SetResult(true);
        var next = await session.ReadAsync();
        await Assert.That(next.Kind).IsEqualTo(DatabaseLinkKind.Update);
        await Assert.That(next.Version).IsEqualTo(UpdateVersion);
    }

    /// <summary>A permission that was granted before another frame passed is checked again, although the writer is free.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ChecksPermissionAgainAfterOtherFrames()
    {
        using var deadline = Deadline();
        var checks = 0;
        var asked = Signal();
        var isReaderFree = Signal();
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var session = await BlockedSession.StartAsync(
            async token =>
            {
                switch (Interlocked.Increment(ref checks))
                {
                    case < ChecksBeforeWaiting:
                    {
                        return true;
                    }

                    case ChecksBeforeWaiting:
                    {
                        asked.SetResult();
                        return await answer.Task.WaitAsync(token);
                    }

                    case ChecksBeforeWaiting + 1:
                    {
                        // The second subscription. It never gets an answer, so it writes nothing.
                        isReaderFree.SetResult();
                        await Task.Delay(Timeout.Infinite, token);
                        return false;
                    }

                    default:
                    {
                        return false;
                    }
                }
            },
            deadline.Token);
        session.Stream.Accept();
        await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(DatabaseLinkKind.Pong);
        await session.Updates.Writer.WriteAsync(new(UpdateVersion, "[1]"u8.ToArray()), deadline.Token);
        await asked.Task.WaitAsync(deadline.Token);
        await session.PingAsync();
        await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(DatabaseLinkKind.Pong);

        // The session reads the next request only after its answer has left the writer.
        await session.SubscribeAsync(SubscriptionId + 1);
        await isReaderFree.Task.WaitAsync(deadline.Token);
        answer.SetResult(true);
        var next = await session.ReadAsync();
        await Assert.That(next.Id).IsEqualTo(SubscriptionId);
        await Assert.That(next.Kind).IsEqualTo(DatabaseLinkKind.Denied);
    }

    /// <summary>A permission check that answers late, or never returns its thread, lets the other frames pass.</summary>
    /// <param name="isSynchronous">Whether the host blocks inside its callback.</param>
    /// <param name="outcomeCode">Frame that must follow the late answer.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, (byte)DatabaseLinkKind.Update)]
    [Arguments(false, (byte)DatabaseLinkKind.Denied)]
    [Arguments(false, (byte)DatabaseLinkKind.Error)]
    [Arguments(true, (byte)DatabaseLinkKind.Update)]
    public async Task SlowPermissionCheckReleasesWriter(bool isSynchronous, byte outcomeCode)
    {
        var outcome = (DatabaseLinkKind)outcomeCode;
        using var deadline = Deadline();
        using var blocked = new ManualResetEventSlim();
        var checks = 0;
        var checkedOnce = Signal();
        var asked = Signal();
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var session = await BlockedSession.StartAsync(
            token =>
            {
                var check = Interlocked.Increment(ref checks);
                if (check <= ChecksBeforeWaiting)
                {
                    if (check == ChecksBeforeWaiting)
                    {
                        checkedOnce.SetResult();
                    }

                    return ValueTask.FromResult(true);
                }

                _ = asked.TrySetResult();
                if (isSynchronous)
                {
                    blocked.Wait(token);
                }

                return new(answer.Task.WaitAsync(token));
            },
            deadline.Token);
        await session.Updates.Writer.WriteAsync(new(UpdateVersion, "[1]"u8.ToArray()), deadline.Token);
        await checkedOnce.Task.WaitAsync(deadline.Token);
        session.Stream.Accept();
        await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(DatabaseLinkKind.Pong);
        await asked.Task.WaitAsync(deadline.Token);
        await session.PingAsync();
        await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(DatabaseLinkKind.Pong);
        if (outcome == DatabaseLinkKind.Error)
        {
            answer.SetException(new InvalidOperationException("The directory service failed."));
        }
        else
        {
            answer.SetResult(outcome == DatabaseLinkKind.Update);
        }

        blocked.Set();
        await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(outcome);
    }

    /// <summary>Creates a bounded test lifetime.</summary>
    /// <returns>Cancellation deadline.</returns>
    private static CancellationTokenSource Deadline() => new(TimeSpan.FromSeconds(TimeoutSeconds));

    /// <summary>Creates a test signal.</summary>
    /// <returns>Unsignaled source.</returns>
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>One subscription whose connection is busy with an answer that the peer does not accept yet.</summary>
    private sealed class BlockedSession : IAsyncDisposable
    {
        /// <summary>Test deadline.</summary>
        private readonly CancellationToken _token;

        /// <summary>Stops the host.</summary>
        private readonly CancellationTokenSource _stopping;

        /// <summary>Running session.</summary>
        private readonly Task _serving;

        /// <summary>Initializes a new instance of the <see cref="BlockedSession"/> class.</summary>
        /// <param name="authorize">Permission check.</param>
        /// <param name="time">Clock for repeated permission checks.</param>
        /// <param name="token">Test deadline.</param>
        private BlockedSession(Func<CancellationToken, ValueTask<bool>> authorize, TimeProvider time, CancellationToken token)
        {
            _token = token;
            _stopping = CancellationTokenSource.CreateLinkedTokenSource(token);
            _serving = DatabaseLinkSession.ServeAsync(
                Stream,
                (_, _, cancellation) => authorize(cancellation),
                static (_, _) => throw new NotSupportedException(),
                (_, cancellation) => Updates.Reader.ReadAllAsync(cancellation),
                TimeSpan.FromSeconds(TimeoutSeconds),
                time,
                _stopping.Token);
        }

        /// <summary>Gets the controlled transport.</summary>
        internal ControlledLinkStream Stream { get; } = new();

        /// <summary>Gets the committed rows.</summary>
        internal Channel<DatabaseLinkUpdate> Updates { get; } = Channel.CreateUnbounded<DatabaseLinkUpdate>();

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            await _stopping.CancelAsync();
            await Assert.That(async () => await _serving).Throws<OperationCanceledException>();
            _stopping.Dispose();
            await Stream.DisposeAsync();
        }

        /// <summary>Subscribes, receives the snapshot and then blocks the writer with the answer to a heartbeat.</summary>
        /// <param name="authorize">Permission check.</param>
        /// <param name="token">Test deadline.</param>
        /// <param name="time">Clock for repeated permission checks, or null for the real one.</param>
        /// <returns>The blocked session.</returns>
        internal static async Task<BlockedSession> StartAsync(Func<CancellationToken, ValueTask<bool>> authorize, CancellationToken token, TimeProvider? time = null)
        {
            var session = new BlockedSession(authorize, time ?? TimeProvider.System, token);
            _ = await DatabaseLinkFrame.ReadAsync(session.Stream.PeerInput, DatabaseLinkFrame.MaximumLength, token);
            await session.SubscribeAsync(SubscriptionId);
            await session.Updates.Writer.WriteAsync(new(1, "[]"u8.ToArray()), token);
            await Assert.That((await session.ReadAsync()).Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
            session.Stream.Stall();
            await session.PingAsync();
            await session.Stream.Waiting.WaitAsync(token);
            return session;
        }

        /// <summary>Requests an observation.</summary>
        /// <param name="id">Correlation identifier.</param>
        /// <returns>Write completion.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal Task SubscribeAsync(int id) => DatabaseLinkWire.WriteAsync(Stream.PeerOutput, DatabaseLinkKind.Subscribe, id, 0, "rows"u8.ToArray(), _token);

        /// <summary>Sends a heartbeat.</summary>
        /// <returns>Write completion.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal Task PingAsync() => DatabaseLinkWire.WriteAsync(Stream.PeerOutput, DatabaseLinkKind.Ping, 0, 0, ReadOnlyMemory<byte>.Empty, _token);

        /// <summary>Reads the next frame.</summary>
        /// <returns>The frame.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal Task<DatabaseLinkMessage> ReadAsync() => DatabaseLinkWire.ReadAsync(Stream.PeerInput, false, _token);
    }
}
