// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

namespace ReactiveDB.Tests;

/// <summary>Verifies multiplexing independently of certificate establishment.</summary>
public sealed class DatabaseLinkSessionTests
{
    /// <summary>Deadline for transport tests.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Bounded test update queue capacity.</summary>
    private const int QueueCapacity = 4;

    /// <summary>Subscription correlation identifier.</summary>
    private const int SubscriptionId = 7;

    /// <summary>Earlier operation correlation identifier.</summary>
    private const int OperationId = 2;

    /// <summary>Initial snapshot version.</summary>
    private const long SnapshotVersion = 3;

    /// <summary>Later snapshot version.</summary>
    private const long UpdateVersion = 4;

    /// <summary>Number of accepted permission checks.</summary>
    private const int AllowedChecks = 2;

    /// <summary>Version withheld after permission revocation.</summary>
    private const long RevokedVersion = 2;

    /// <summary>Total checks after permission revocation.</summary>
    private const int RevokedChecks = 3;

    /// <summary>Version acknowledgement length.</summary>
    private const int AcknowledgementLength = 2;

    /// <summary>Reactive V1 acknowledgement.</summary>
    private static readonly byte[] Accepted = [0, 1];

    /// <summary>Rejects a duplex stream before any callback if the host has not established mutual TLS.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RequiresAuthenticatedServerStream()
    {
        await using var transport = new MemoryStream();
        await using var stream = new SslStream(transport, true);
        await Assert.That(async () => await DatabaseLinkServer.ServeReactiveAsync(
            stream,
            static (_, _, _) => throw new InvalidDataException(),
            static (_, _) => throw new InvalidDataException(),
            static (_, _) => throw new InvalidDataException(),
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(transport.Length).IsEqualTo(0L);
    }

    /// <summary>Reports a read that the operating system aborts during a shutdown of the host as a cancellation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AbortedReadDuringShutdownIsCancellation()
    {
        using var shutdown = new CancellationTokenSource();
        await using var stream = new AbortingStream(shutdown);
        await Assert.That(async () => await DatabaseLinkSession.ServeAsync(
            stream,
            static (_, _, _) => ValueTask.FromResult(true),
            static (_, _) => Task.FromResult(Array.Empty<byte>()),
            static (_, token) => FiniteSnapshot(false, token),
            shutdown.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks independent watches, operation results, and unsubscribe cancellation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MultiplexesWatchesAndOperations()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using var server = await listener.AcceptTcpClientAsync(timeout.Token);
        var updates = Channel.CreateBounded<DatabaseLinkUpdate>(QueueCapacity);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var serving = DatabaseLinkSession.ServeAsync(
            server.GetStream(),
            static (_, _, _) => ValueTask.FromResult(true),
            static (_, _) => Task.FromResult("ok"u8.ToArray()),
            (_, token) => Observe(updates.Reader, stopped, token),
            timeout.Token);
        var stream = client.GetStream();
        await Assert.That((await DatabaseLinkFrame.ReadAsync(stream, AcknowledgementLength, timeout.Token)).SequenceEqual(Accepted)).IsTrue();
        await DatabaseLinkWire.WriteAsync(stream, DatabaseLinkKind.Subscribe, SubscriptionId, 0, "rows"u8.ToArray(), timeout.Token);
        await updates.Writer.WriteAsync(new(SnapshotVersion, "[]"u8.ToArray()), timeout.Token);
        var snapshot = await DatabaseLinkWire.ReadAsync(stream, false, timeout.Token);
        await Assert.That(snapshot.Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
        await Assert.That(snapshot.Id).IsEqualTo(SubscriptionId);
        await Assert.That(snapshot.Version).IsEqualTo(SnapshotVersion);
        await DatabaseLinkWire.WriteAsync(stream, DatabaseLinkKind.Execute, OperationId, 0, "query"u8.ToArray(), timeout.Token);
        var result = await DatabaseLinkWire.ReadAsync(stream, false, timeout.Token);
        await Assert.That(result.Kind).IsEqualTo(DatabaseLinkKind.Result);
        await Assert.That(result.Id).IsEqualTo(OperationId);
        await Assert.That(Encoding.ASCII.GetString(result.Payload)).IsEqualTo("ok");
        await updates.Writer.WriteAsync(new(UpdateVersion, "[1]"u8.ToArray()), timeout.Token);
        var update = await DatabaseLinkWire.ReadAsync(stream, false, timeout.Token);
        await Assert.That(update.Kind).IsEqualTo(DatabaseLinkKind.Update);
        await Assert.That(update.Version).IsEqualTo(UpdateVersion);
        await DatabaseLinkWire.WriteAsync(stream, DatabaseLinkKind.Unsubscribe, SubscriptionId, 0, ReadOnlyMemory<byte>.Empty, timeout.Token);
        await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, timeout.Token)).Kind).IsEqualTo(DatabaseLinkKind.Completed);
        await stopped.Task.WaitAsync(timeout.Token);
        await DatabaseLinkWire.WriteAsync(stream, DatabaseLinkKind.Ping, 0, 0, ReadOnlyMemory<byte>.Empty, timeout.Token);
        await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, timeout.Token)).Kind).IsEqualTo(DatabaseLinkKind.Pong);
        await timeout.CancelAsync();
        await Assert.That(async () => await serving).Throws<OperationCanceledException>();
    }

    /// <summary>Checks that revocation prevents any further data emission.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReauthorizesEverySubscriptionEmission()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using var server = await listener.AcceptTcpClientAsync(timeout.Token);
        var checks = 0;
        var updates = Channel.CreateBounded<DatabaseLinkUpdate>(QueueCapacity);
        var serving = DatabaseLinkSession.ServeAsync(
            server.GetStream(),
            (_, _, _) => ValueTask.FromResult(Interlocked.Increment(ref checks) <= AllowedChecks),
            static (_, _) => Task.FromResult(Array.Empty<byte>()),
            (_, token) => updates.Reader.ReadAllAsync(token),
            timeout.Token);
        var stream = client.GetStream();
        _ = await DatabaseLinkFrame.ReadAsync(stream, AcknowledgementLength, timeout.Token);
        await DatabaseLinkWire.WriteAsync(stream, DatabaseLinkKind.Subscribe, 1, 0, "rows"u8.ToArray(), timeout.Token);
        await updates.Writer.WriteAsync(new(1, "[]"u8.ToArray()), timeout.Token);
        await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, timeout.Token)).Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
        await updates.Writer.WriteAsync(new(RevokedVersion, "[1]"u8.ToArray()), timeout.Token);
        await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, timeout.Token)).Kind).IsEqualTo(DatabaseLinkKind.Denied);
        await Assert.That(Volatile.Read(ref checks)).IsEqualTo(RevokedChecks);
        await timeout.CancelAsync();
        await Assert.That(async () => await serving).Throws<OperationCanceledException>();
    }

    /// <summary>Checks the worker limit and reuse after explicit removal.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BoundsActiveWorkersAndReusesReleasedSlot()
    {
        const int maximumWorkers = 32;
        const int rejectedId = maximumWorkers + 1;
        const int replacementId = rejectedId + 1;
        var stopped = 0;
        await WithSessionAsync(
            static async (stream, token) =>
            {
                for (var id = 1; id <= maximumWorkers; id++)
                {
                    await SendNamedAsync(stream, DatabaseLinkKind.Subscribe, id, "rows", token);
                    await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
                }

                await SendNamedAsync(stream, DatabaseLinkKind.Subscribe, rejectedId, "rows", token);
                var rejected = await DatabaseLinkWire.ReadAsync(stream, false, token);
                await Assert.That(rejected.Kind).IsEqualTo(DatabaseLinkKind.Error);
                await Assert.That(rejected.Id).IsEqualTo(rejectedId);
                await DatabaseLinkWire.WriteAsync(stream, DatabaseLinkKind.Unsubscribe, 1, 0, ReadOnlyMemory<byte>.Empty, token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Completed);
                await SendNamedAsync(stream, DatabaseLinkKind.Subscribe, replacementId, "rows", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
            },
            watch: (name, token) => HoldSnapshot(
                () =>
                {
                    _ = Interlocked.Increment(ref stopped);
                },
                token));
        await Assert.That(Volatile.Read(ref stopped)).IsEqualTo(rejectedId);
    }

    /// <summary>Checks duplicate active identifiers terminate the session and dispose workers.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RejectsDuplicateActiveIdentifiers()
    {
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await WithSessionAsync(
            static async (stream, token) =>
            {
                await SendNamedAsync(stream, DatabaseLinkKind.Subscribe, SubscriptionId, "rows", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
                await SendNamedAsync(stream, DatabaseLinkKind.Execute, SubscriptionId, "rows", token);
                var remaining = new byte[1];
                await Assert.That(await stream.ReadAsync(remaining, token)).IsEqualTo(0);
            },
            watch: (name, token) => HoldSnapshot(
                () =>
                {
                    _ = stopped.TrySetResult();
                },
                token),
            malformed: true);
        await Assert.That(stopped.Task.IsCompleted).IsTrue();
    }

    /// <summary>Checks rejected permissions never invoke execution or observation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DeniesBeforeInvokingDelegates()
    {
        var calls = 0;
        await WithSessionAsync(
            static async (stream, token) =>
            {
                await SendNamedAsync(stream, DatabaseLinkKind.Execute, OperationId, "rows", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Denied);
                await SendNamedAsync(stream, DatabaseLinkKind.Subscribe, SubscriptionId, "rows", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Denied);
                await VerifyHeartbeatAsync(stream, token);
            },
            authorize: static (_, _, _) => ValueTask.FromResult(false),
            execute: (_, _) =>
        {
            _ = Interlocked.Increment(ref calls);
            return Task.FromResult(Array.Empty<byte>());
        },
            watch: (name, token) =>
        {
            _ = Interlocked.Increment(ref calls);
            return FiniteSnapshot(false, token);
        });
        await Assert.That(Volatile.Read(ref calls)).IsEqualTo(0);
    }

    /// <summary>Checks failures and oversized output remain isolated to one identifier.</summary>
    /// <param name="subscription">Whether the failing request observes rows.</param>
    /// <param name="oversized">Whether output exceeds the wire bound.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task IsolatesOperationAndObservationFailures(bool subscription, bool oversized) =>
        WithSessionAsync(
            async (stream, token) =>
            {
                await SendNamedAsync(stream, subscription ? DatabaseLinkKind.Subscribe : DatabaseLinkKind.Execute, OperationId, "bad", token);
                var failed = await DatabaseLinkWire.ReadAsync(stream, false, token);
                await Assert.That(failed.Kind).IsEqualTo(DatabaseLinkKind.Error);
                await Assert.That(failed.Id).IsEqualTo(OperationId);
                await SendNamedAsync(stream, DatabaseLinkKind.Execute, SubscriptionId, "good", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Result);
                await VerifyHeartbeatAsync(stream, token);
            },
            execute: (name, _) => name == "good" ? Task.FromResult("ok"u8.ToArray()) : FailedResult(oversized),
            watch: (name, token) => oversized ? FiniteSnapshot(true, token) : throw new InvalidOperationException("Expected watch failure."));

    /// <summary>Checks finite workers complete, are pruned, and tolerate repeated removal.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CompletesFiniteWorkersAndIgnoresUnknownRemoval() =>
        WithSessionAsync(
            static async (stream, token) =>
            {
                await SendNamedAsync(stream, DatabaseLinkKind.Subscribe, SubscriptionId, "rows", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Completed);
                await SendNamedAsync(stream, DatabaseLinkKind.Execute, OperationId, "rows", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Result);
                await DatabaseLinkWire.WriteAsync(stream, DatabaseLinkKind.Unsubscribe, SubscriptionId, 0, ReadOnlyMemory<byte>.Empty, token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Completed);
                await VerifyHeartbeatAsync(stream, token);
            });

    /// <summary>Checks EOF cancels an active worker and joins its disposal.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisconnectDisposesActiveWorkers()
    {
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await WithSessionAsync(
            async (stream, token) =>
            {
                await SendNamedAsync(stream, DatabaseLinkKind.Subscribe, SubscriptionId, "rows", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
                stream.Close();
                await stopped.Task.WaitAsync(token);
            },
            watch: (name, token) => HoldSnapshot(
                () =>
                {
                    _ = stopped.TrySetResult();
                },
                token),
            disconnected: true);
        await Assert.That(stopped.Task.IsCompleted).IsTrue();
    }

    /// <summary>A running operation must not silence heartbeats, and later operations keep their order.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AnswersHeartbeatWhileOperationRuns()
    {
        const int laterId = OperationId + 1;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await WithSessionAsync(
            async (stream, token) =>
            {
                await SendNamedAsync(stream, DatabaseLinkKind.Execute, OperationId, "slow", token);
                await SendNamedAsync(stream, DatabaseLinkKind.Execute, laterId, "fast", token);
                await VerifyHeartbeatAsync(stream, token);
                release.SetResult();
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Id).IsEqualTo(OperationId);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Id).IsEqualTo(laterId);
            },
            execute: async (name, token) =>
            {
                if (name == "slow")
                {
                    await release.Task.WaitAsync(token);
                }

                return "ok"u8.ToArray();
            });
    }

    /// <summary>A released client sends any number of commands at once. They wait for their turn, while heartbeats and removals continue.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task KeepsCommandsOfOldClientsWaiting()
    {
        const int commands = 100;
        const int watchId = commands + 1;
        using var permits = new SemaphoreSlim(0);
        await WithSessionAsync(
            async (stream, token) =>
            {
                await SendNamedAsync(stream, DatabaseLinkKind.Subscribe, watchId, "rows", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
                for (var id = 1; id <= commands; id++)
                {
                    await SendNamedAsync(stream, DatabaseLinkKind.Execute, id, "slow", token);
                }

                await VerifyHeartbeatAsync(stream, token);
                await DatabaseLinkWire.WriteAsync(stream, DatabaseLinkKind.Unsubscribe, watchId, 0, ReadOnlyMemory<byte>.Empty, token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Completed);
                _ = permits.Release(commands);
                for (var id = 1; id <= commands; id++)
                {
                    var result = await DatabaseLinkWire.ReadAsync(stream, false, token);
                    await Assert.That(result.Kind).IsEqualTo(DatabaseLinkKind.Result);
                    await Assert.That(result.Id).IsEqualTo(id);
                }
            },
            execute: async (name, token) =>
            {
                await permits.WaitAsync(token);
                return "ok"u8.ToArray();
            },
            watch: static (_, token) => HoldSnapshot(static () => { }, token));
    }

    /// <summary>A full operation queue refuses the next operation at once, while heartbeats and removals continue.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RefusesExcessOperationsWithoutWaiting()
    {
        const int maximumOperations = 1024;
        const int excessId = maximumOperations + 1;
        const int watchId = excessId + 1;
        using var permits = new SemaphoreSlim(0);
        var started = 0;
        await WithSessionAsync(
            async (stream, token) =>
            {
                await SendNamedAsync(stream, DatabaseLinkKind.Subscribe, watchId, "rows", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
                for (var id = 1; id <= excessId; id++)
                {
                    await SendNamedAsync(stream, DatabaseLinkKind.Execute, id, "slow", token);
                }

                var refused = await DatabaseLinkWire.ReadAsync(stream, false, token);
                await Assert.That(refused.Kind).IsEqualTo(DatabaseLinkKind.Error);
                await Assert.That(refused.Id).IsEqualTo(excessId);
                await VerifyHeartbeatAsync(stream, token);
                await DatabaseLinkWire.WriteAsync(stream, DatabaseLinkKind.Unsubscribe, watchId, 0, ReadOnlyMemory<byte>.Empty, token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Completed);
                _ = permits.Release(excessId);
                for (var id = 1; id <= maximumOperations; id++)
                {
                    var result = await DatabaseLinkWire.ReadAsync(stream, false, token);
                    await Assert.That(result.Kind).IsEqualTo(DatabaseLinkKind.Result);
                    await Assert.That(result.Id).IsEqualTo(id);
                }

                await Assert.That(Volatile.Read(ref started)).IsEqualTo(maximumOperations);
                await SendNamedAsync(stream, DatabaseLinkKind.Execute, excessId, "slow", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Result);
            },
            execute: async (name, token) =>
            {
                _ = Interlocked.Increment(ref started);
                await permits.WaitAsync(token);
                return "ok"u8.ToArray();
            },
            watch: static (_, token) => HoldSnapshot(static () => { }, token));
    }

    /// <summary>A second request and a removal with the identifier of a running or waiting operation are protocol errors.</summary>
    /// <param name="kindCode">Second request.</param>
    /// <param name="isWaiting">Whether the operation still waits for its predecessor.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments((byte)DatabaseLinkKind.Execute, false)]
    [Arguments((byte)DatabaseLinkKind.Execute, true)]
    [Arguments((byte)DatabaseLinkKind.Subscribe, false)]
    [Arguments((byte)DatabaseLinkKind.Subscribe, true)]
    [Arguments((byte)DatabaseLinkKind.Unsubscribe, false)]
    [Arguments((byte)DatabaseLinkKind.Unsubscribe, true)]
    public async Task RejectsIdentifierOfActiveOperation(byte kindCode, bool isWaiting)
    {
        var kind = (DatabaseLinkKind)kindCode;
        var started = 0;
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await WithSessionAsync(
            async (stream, token) =>
            {
                await SendNamedAsync(stream, DatabaseLinkKind.Execute, OperationId, "slow", token);
                await running.Task.WaitAsync(token);
                if (isWaiting)
                {
                    await SendNamedAsync(stream, DatabaseLinkKind.Execute, SubscriptionId, "slow", token);
                }

                await SendNamedAsync(stream, kind, isWaiting ? SubscriptionId : OperationId, kind == DatabaseLinkKind.Unsubscribe ? string.Empty : "rows", token);
                await Assert.That(await stream.ReadAsync(new byte[1], token)).IsEqualTo(0);
            },
            execute: async (name, token) =>
            {
                _ = Interlocked.Increment(ref started);
                _ = running.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return [];
            },
            malformed: true);
        await Assert.That(Volatile.Read(ref started)).IsEqualTo(1);
    }

    /// <summary>A disconnect is noticed while operations wait, also with a full queue. It cancels the running operation and never starts the others.</summary>
    /// <param name="operations">Requested operations.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(1025)]
    public async Task DisconnectCancelsRunningAndWaitingOperations(int operations)
    {
        var started = 0;
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await WithSessionAsync(
            async (stream, token) =>
            {
                for (var id = 1; id <= operations; id++)
                {
                    await SendNamedAsync(stream, DatabaseLinkKind.Execute, id, "slow", token);
                }

                await running.Task.WaitAsync(token);
                if (operations > OperationId)
                {
                    // Reading the refusal avoids a reset of the connection.
                    await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Error);
                }

                stream.Close();
            },
            execute: async (name, token) =>
            {
                _ = Interlocked.Increment(ref started);
                _ = running.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
                return [];
            },
            disconnected: true);
        await Assert.That(Volatile.Read(ref started)).IsEqualTo(1);
    }

    /// <summary>A peer can reuse an identifier as soon as it has the terminal frame.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ReusesIdentifierAfterTerminalFrame() =>
        WithSessionAsync(
            static async (stream, token) =>
            {
                const int rounds = 200;
                for (var round = 0; round < rounds; round++)
                {
                    await SendNamedAsync(stream, DatabaseLinkKind.Subscribe, SubscriptionId, "rows", token);
                    await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Snapshot);
                    await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Completed);
                    await SendNamedAsync(stream, DatabaseLinkKind.Execute, SubscriptionId, "rows", token);
                    await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Result);
                }
            });

    /// <summary>A permission check that gives up affects only its own request.</summary>
    /// <param name="subscription">Whether the request observes rows.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task IsolatesCanceledPermissionCheck(bool subscription) =>
        WithSessionAsync(
            async (stream, token) =>
            {
                await SendNamedAsync(stream, subscription ? DatabaseLinkKind.Subscribe : DatabaseLinkKind.Execute, OperationId, "rows", token);
                await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Error);
                await VerifyHeartbeatAsync(stream, token);
            },
            authorize: static (_, _, _) => throw new OperationCanceledException("The directory service gave up."));

    /// <summary>A silent peer, and one that sends but never reads, cannot keep a session.</summary>
    /// <param name="request">Whether the peer sends a request whose answer it does not read.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EndsUnresponsivePeer(bool request)
    {
        const int timeoutMilliseconds = 500;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        await using var stream = new ControlledLinkStream();
        var serving = stream.ServeAsync(TimeSpan.FromMilliseconds(timeoutMilliseconds), deadline.Token);
        _ = await DatabaseLinkFrame.ReadAsync(stream.PeerInput, AcknowledgementLength, deadline.Token);
        if (request)
        {
            stream.Stall();
            await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Ping, 0, 0, ReadOnlyMemory<byte>.Empty, deadline.Token);
        }

        await Assert.That(async () => await serving).Throws<IOException>();
        await Assert.That(deadline.IsCancellationRequested).IsFalse();
    }

    /// <summary>Runs an authenticated-transport-independent protocol scenario.</summary>
    /// <param name="verify">Protocol assertions.</param>
    /// <param name="authorize">Optional permission checker.</param>
    /// <param name="execute">Optional operation executor.</param>
    /// <param name="watch">Optional observation factory.</param>
    /// <param name="malformed">Whether the scenario sends an invalid request.</param>
    /// <param name="disconnected">Whether the peer closes the stream.</param>
    /// <returns>Verification completion.</returns>
    private static async Task WithSessionAsync(
        Func<Stream, CancellationToken, Task> verify,
        Func<string, bool, CancellationToken, ValueTask<bool>>? authorize = null,
        Func<string, CancellationToken, Task<byte[]>>? execute = null,
        Func<string, CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>>? watch = null,
        bool malformed = false,
        bool disconnected = false)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using var server = await listener.AcceptTcpClientAsync(timeout.Token);
        var serving = DatabaseLinkSession.ServeAsync(
            server.GetStream(),
            authorize ?? (static (_, _, _) => ValueTask.FromResult(true)),
            execute ?? (static (_, _) => Task.FromResult("ok"u8.ToArray())),
            watch ?? (static (_, token) => FiniteSnapshot(false, token)),
            timeout.Token);
        var stream = client.GetStream();
        _ = await DatabaseLinkFrame.ReadAsync(stream, AcknowledgementLength, timeout.Token);
        await verify(stream, timeout.Token);
        if (malformed)
        {
            await Assert.That(async () => await serving).Throws<InvalidDataException>();
            return;
        }

        if (disconnected)
        {
            await Assert.That(async () => await serving).Throws<EndOfStreamException>();
            return;
        }

        await timeout.CancelAsync();
        await Assert.That(async () => await serving).Throws<OperationCanceledException>();
    }

    /// <summary>Sends one registered operation name.</summary>
    /// <param name="stream">Client stream.</param>
    /// <param name="kind">Request kind.</param>
    /// <param name="id">Correlation identifier.</param>
    /// <param name="name">Registered operation name.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Write completion.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task SendNamedAsync(Stream stream, DatabaseLinkKind kind, int id, string name, CancellationToken token) =>
        DatabaseLinkWire.WriteAsync(stream, kind, id, 0, Encoding.ASCII.GetBytes(name), token);

    /// <summary>Checks that the connection remains responsive.</summary>
    /// <param name="stream">Client stream.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyHeartbeatAsync(Stream stream, CancellationToken token)
    {
        await DatabaseLinkWire.WriteAsync(stream, DatabaseLinkKind.Ping, 0, 0, ReadOnlyMemory<byte>.Empty, token);
        await Assert.That((await DatabaseLinkWire.ReadAsync(stream, false, token)).Kind).IsEqualTo(DatabaseLinkKind.Pong);
    }

    /// <summary>Returns an oversized result or throws a deterministic operation failure.</summary>
    /// <param name="oversized">Whether to return an oversized payload.</param>
    /// <returns>Operation result.</returns>
    /// <exception cref="InvalidOperationException">Expected operation failure.</exception>
    private static Task<byte[]> FailedResult(bool oversized) => oversized
        ? Task.FromResult(new byte[DatabaseLinkWire.MaximumPayloadLength + 1])
        : throw new InvalidOperationException("Expected operation failure.");

    /// <summary>Produces one snapshot then completes.</summary>
    /// <param name="oversized">Whether the snapshot exceeds the payload bound.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>One complete snapshot.</returns>
    private static async IAsyncEnumerable<DatabaseLinkUpdate> FiniteSnapshot(bool oversized, [EnumeratorCancellation] CancellationToken token)
    {
        await Task.CompletedTask.WaitAsync(token);
        yield return new(1, oversized ? new byte[DatabaseLinkWire.MaximumPayloadLength + 1] : "[]"u8.ToArray());
    }

    /// <summary>Produces one snapshot and waits for cancellation before recording disposal.</summary>
    /// <param name="stopped">Disposal callback.</param>
    /// <param name="token">Worker cancellation.</param>
    /// <returns>One snapshot followed by a pending observation.</returns>
    private static async IAsyncEnumerable<DatabaseLinkUpdate> HoldSnapshot(Action stopped, [EnumeratorCancellation] CancellationToken token)
    {
        try
        {
            yield return new(1, "[]"u8.ToArray());
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }
        finally
        {
            stopped();
        }
    }

    /// <summary>Observes test updates and signals enumerator disposal.</summary>
    /// <param name="reader">Update queue.</param>
    /// <param name="stopped">Disposal signal.</param>
    /// <param name="token">Observation cancellation.</param>
    /// <returns>Queued updates.</returns>
    private static async IAsyncEnumerable<DatabaseLinkUpdate> Observe(ChannelReader<DatabaseLinkUpdate> reader, TaskCompletionSource stopped, [EnumeratorCancellation] CancellationToken token)
    {
        try
        {
            await foreach (var value in reader.ReadAllAsync(token))
            {
                yield return value;
            }
        }
        finally
        {
            _ = stopped.TrySetResult();
        }
    }

    /// <summary>Cancels the host during the first read and then fails like an aborted Windows socket.</summary>
    /// <param name="shutdown">Host cancellation.</param>
    private sealed class AbortingStream(CancellationTokenSource shutdown) : MemoryStream
    {
        /// <inheritdoc/>
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await shutdown.CancelAsync();
            throw new IOException("The I/O operation has been aborted.");
        }
    }
}
