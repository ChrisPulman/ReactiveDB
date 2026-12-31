// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Threading.Channels;

namespace ReactiveDB.Tests;

/// <summary>Exercises terminal connection failures and independent caller cancellation.</summary>
public sealed class ReconnectingDatabaseLinkTests
{
    /// <summary>Command name.</summary>
    private const string WriteOperation = "write";

    /// <summary>Maximum test lifetime in seconds.</summary>
    private const int TimeoutSeconds = TestHangGuard.Seconds;

    /// <summary>Initial connection plus one replacement.</summary>
    private const int ExpectedConnectionAttempts = 2;

    /// <summary>Verifies authentication failures are terminal and preserve the original error.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AuthenticationFailureIsNotRetried()
    {
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(token =>
        {
            _ = Interlocked.Increment(ref attempts);
            return Task.FromException<DatabaseLinkClient>(new AuthenticationException("Untrusted peer."));
        });
        await Assert.That(async () => await link.ExecuteAsync("read", CancellationToken.None)).Throws<AuthenticationException>();
        await Assert.That(async () => await link.ExecuteAsync("read", CancellationToken.None)).Throws<AuthenticationException>();
        var states = new RecordingObserver<DatabaseLinkConnectionState>();
        using var subscription = link.ConnectionState.Subscribe(states);
        using var deadline = Deadline();
        await Assert.That(await states.Values.Reader.ReadAsync(deadline.Token)).IsEqualTo(DatabaseLinkConnectionState.Faulted);
        await Assert.That(attempts).IsEqualTo(1);
    }

    /// <summary>Verifies protocol failures are terminal rather than reconnectable I/O failures.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InvalidProtocolIsNotRetried()
    {
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(token =>
        {
            _ = Interlocked.Increment(ref attempts);
            return Task.FromException<DatabaseLinkClient>(new InvalidDataException("Unsupported protocol."));
        });
        await Assert.That(async () => await link.ExecuteAsync("read", CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(attempts).IsEqualTo(1);
    }

    /// <summary>Verifies canceling a waiter does not cancel the shared connection attempt.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CallerCancellationDoesNotCancelSharedConnect()
    {
        CancellationToken sharedToken = default;
        var pending = new TaskCompletionSource<DatabaseLinkClient>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var link = new ReconnectingDatabaseLink(token =>
        {
            sharedToken = token;
            return pending.Task.WaitAsync(token);
        });
        using var caller = new CancellationTokenSource();
        await caller.CancelAsync();
        await Assert.That(async () => await link.ExecuteAsync("read", caller.Token)).Throws<OperationCanceledException>();
        await Assert.That(sharedToken.IsCancellationRequested).IsFalse();
    }

    /// <summary>Checks shared reconnection restores two independent query watchers.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RestoresTwoWatchersOnOneReplacementConnection()
    {
        using var deadline = Deadline();
        var database = new Database();
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string> { ["read"] = "SELECT 1 AS id" },
            new Dictionary<string, string>(),
            static (_, _, _) => ValueTask.FromResult(true),
            ["read"]);
        await using var host = new DatabaseLinkReactiveTests.Loopback(endpoint);
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(token =>
        {
            _ = Interlocked.Increment(ref attempts);
            return host.ConnectAsync(token);
        });
        await using var first = link.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await using var second = link.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(deadline.Token);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        var observer = new RecordingObserver<QueryObservation>();
        using var subscription = link.ObserveQuery("read", deadline.Token).Subscribe(observer);
        var initial = await observer.Values.Reader.ReadAsync(deadline.Token);
        host.Disconnect();
        var restored = await observer.Values.Reader.ReadAsync(deadline.Token);
        await Assert.That(restored.Version).IsEqualTo(initial.Version);
        await Assert.That(restored.Rows.Length).IsEqualTo(1);
        await Assert.That(await first.MoveNextAsync()).IsTrue();
        await Assert.That(await second.MoveNextAsync()).IsTrue();
        await Assert.That(first.Current.Rows.Length).IsEqualTo(1);
        await Assert.That(second.Current.Rows.Length).IsEqualTo(1);
        await Assert.That(attempts).IsEqualTo(ExpectedConnectionAttempts);
    }

    /// <summary>Checks lifecycle notifications include initial connection, retry, and disposal.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReportsConnectionRetryAndDisposalStates()
    {
        using var deadline = Deadline();
        var database = new Database();
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string> { ["read"] = "SELECT 1" },
            new Dictionary<string, string>(),
            static (_, _, _) => ValueTask.FromResult(true),
            ["read"]);
        await using var host = new DatabaseLinkReactiveTests.Loopback(endpoint);
        var attempts = 0;
        var permitFirstAttempt = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var link = new ReconnectingDatabaseLink(async token =>
        {
            await permitFirstAttempt.Task.WaitAsync(token);
            if (Interlocked.Increment(ref attempts) == 1)
            {
                throw new IOException("Offline.");
            }

            return await host.ConnectAsync(token);
        });
        var states = new RecordingObserver<DatabaseLinkConnectionState>();
        using var subscription = link.ConnectionState.Subscribe(states);
        await Assert.That(await states.Values.Reader.ReadAsync(deadline.Token)).IsEqualTo(DatabaseLinkConnectionState.Connecting);
        permitFirstAttempt.SetResult();
        await Assert.That(await states.Values.Reader.ReadAsync(deadline.Token)).IsEqualTo(DatabaseLinkConnectionState.Reconnecting);
        await WaitForStateAsync(states, DatabaseLinkConnectionState.Connected, deadline.Token);
        await link.DisposeAsync();
        await WaitForStateAsync(states, DatabaseLinkConnectionState.Disposed, deadline.Token);
        await states.Values.Reader.Completion.WaitAsync(deadline.Token);
        await Assert.That(attempts).IsEqualTo(ExpectedConnectionAttempts);
        await Assert.That(async () => await link.ExecuteAsync("read", deadline.Token)).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks disposal cancels a blocked shared connection and outstanding caller.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisposalCancelsPendingConnectionAndWaiter()
    {
        using var deadline = Deadline();
        var pending = new TaskCompletionSource<DatabaseLinkClient>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken connectionToken = default;
        await using var link = new ReconnectingDatabaseLink(token =>
        {
            connectionToken = token;
            return pending.Task.WaitAsync(token);
        });
        var executing = link.ExecuteAsync("read", deadline.Token);
        await link.DisposeAsync();
        await Assert.That(async () => await executing).Throws<OperationCanceledException>();
        await Assert.That(connectionToken.IsCancellationRequested).IsTrue();
    }

    /// <summary>Checks an accepted command with a lost response is submitted exactly once.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DoesNotReplayCommandAfterLostResponse()
    {
        using var deadline = Deadline();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var socket = new TcpClient();
        await socket.ConnectAsync((IPEndPoint)listener.LocalEndpoint, deadline.Token);
        using var accepted = await listener.AcceptTcpClientAsync(deadline.Token);
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE committed_commands (id INTEGER)", deadline.Token);
        var server = AcceptCommandAndDropResponseAsync(accepted.GetStream(), database, deadline.Token);
        var firstClient = await DatabaseLinkClient.OpenReactiveAsync(socket.GetStream(), deadline.Token);
        await using var replacementStream = new ControlledLinkStream();
        var replacement = await replacementStream.OpenAsync(deadline.Token);
        var attempts = 0;
        var retried = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var link = new ReconnectingDatabaseLink(token =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                return Task.FromResult(firstClient);
            }

            _ = retried.TrySetResult();
            return Task.FromResult(replacement);
        });
        var failure = await Assert.That(async () => await link.ExecuteAsync(WriteOperation, deadline.Token)).Throws<IOException>();
        await Assert.That(failure!.Message).Contains("may have completed");
        await server.WaitAsync(deadline.Token);
        await retried.Task.WaitAsync(deadline.Token);
        var read = link.ExecuteAsync("read", deadline.Token);
        var request = await DatabaseLinkWire.ReadAsync(replacementStream.PeerInput, true, deadline.Token);
        await Assert.That(System.Text.Encoding.ASCII.GetString(request.Payload)).IsEqualTo("read");
        await DatabaseLinkWire.WriteAsync(replacementStream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "1"u8.ToArray(), deadline.Token);
        _ = await read;
        await Assert.That(attempts).IsEqualTo(ExpectedConnectionAttempts);
        var committed = await database.Current.QuerySql("SELECT count(*) AS writes FROM committed_commands", deadline.Token).SingleAsync();
        await Assert.That(committed["writes"]).IsEqualTo(1L);
    }

    /// <summary>Checks that every delay stays inside its bounds and keeps its jitter at the cap.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task BoundsRetryDelayWithJitter()
    {
        const int samples = 200;
        const int cappedAttempt = 40;
        const double initial = 100;
        const double maximum = 5000;
        const double least = 0.75;
        var delays = new HashSet<double>();
        for (var sample = 0; sample < samples; sample++)
        {
            var first = ReconnectingDatabaseLink.RetryDelay(0).TotalMilliseconds;
            await Assert.That(first >= initial * least && first <= initial).IsTrue();
            var capped = ReconnectingDatabaseLink.RetryDelay(cappedAttempt).TotalMilliseconds;
            await Assert.That(capped >= maximum * least && capped <= maximum).IsTrue();
            _ = delays.Add(capped);
        }

        await Assert.That(delays.Count > 1).IsTrue();
    }

    /// <summary>Checks that a stable connection forgets the failures before it and a short one does not.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StableConnectionStartsNewRetrySeries()
    {
        const int failures = 5;
        await Assert.That(ReconnectingDatabaseLink.PrecedingFailures(failures, TimeSpan.FromMinutes(1))).IsEqualTo(0);
        await Assert.That(ReconnectingDatabaseLink.PrecedingFailures(failures, TimeSpan.FromSeconds(1))).IsEqualTo(failures);
    }

    /// <summary>Checks that connection attempts which time out are repeated.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RetriesTimedOutAttempts()
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream();
        var client = await stream.OpenAsync(deadline.Token);
        var failures = new Queue<Exception>([new TimeoutException(), new OperationCanceledException(), new SocketException((int)SocketError.HostUnreachable)]);
        await using var link = new ReconnectingDatabaseLink(_ => failures.TryDequeue(out var failure)
            ? Task.FromException<DatabaseLinkClient>(failure)
            : Task.FromResult(client));
        var command = link.ExecuteAsync("read", deadline.Token);
        var request = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        await Assert.That((await command).Length).IsEqualTo("ok".Length);
        await Assert.That(failures.Count).IsEqualTo(0);
    }

    /// <summary>Checks that a peer which accepts the connection but never answers does not stop the reconnection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RepeatsAttemptWithSilentPeer()
    {
        const int limitMilliseconds = 200;
        using var deadline = Deadline();
        await using var silent = new ControlledLinkStream();
        await using var stream = new ControlledLinkStream();
        var client = await stream.OpenAsync(deadline.Token);
        var attempts = 0;
        CancellationToken accepted = default;
        await using var link = new ReconnectingDatabaseLink(
            async token =>
            {
                accepted = token;
                attempts++;
                return attempts == 1 ? await DatabaseLinkClient.OpenReactiveAsync(silent, token) : client;
            },
            TimeSpan.FromMilliseconds(limitMilliseconds));
        var command = link.ExecuteAsync("read", deadline.Token);
        var request = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);

        // The limit ends with the attempt, so it does not reach the connection.
        await Task.Delay(limitMilliseconds + limitMilliseconds, deadline.Token);
        await Assert.That(accepted.IsCancellationRequested).IsFalse();
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        await Assert.That((await command).Length).IsEqualTo("ok".Length);
        await Assert.That(attempts).IsEqualTo(ExpectedConnectionAttempts);
    }

    /// <summary>Checks that calls on a connection which was closed underneath them end as a lost connection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ReportsUncertainCommandWhenClientCloses()
    {
        const int replacementAttempt = 2;
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream();
        var client = await stream.OpenAsync(deadline.Token);
        await using var second = new ControlledLinkStream();
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(ConnectAsync);
        await using var states = link.WatchStateAsync(deadline.Token).GetAsyncEnumerator(deadline.Token);
        await WaitForConnectedAsync();
        var command = link.ExecuteAsync(WriteOperation, deadline.Token);
        _ = await ReadOperationAsync(stream, deadline.Token);
        await client.DisposeAsync();
        var failure = await Assert.That(async () => await command).Throws<IOException>();
        await Assert.That(failure!.Message).Contains("may have completed");
        await WaitForConnectedAsync();
        var next = link.ExecuteAsync("read", deadline.Token);
        var request = await ReadOperationAsync(second, deadline.Token);
        await Assert.That(System.Text.Encoding.ASCII.GetString(request.Payload)).IsEqualTo("read");
        await DatabaseLinkWire.WriteAsync(second.PeerOutput, DatabaseLinkKind.Result, request.Id, 0, "ok"u8.ToArray(), deadline.Token);
        _ = await next;

        Task<DatabaseLinkClient> ConnectAsync(CancellationToken token) => Interlocked.Increment(ref attempts) switch
        {
            1 => Task.FromResult(client),
            replacementAttempt => second.OpenAsync(token),
            _ => Task.FromException<DatabaseLinkClient>(new InvalidOperationException("The replacement connection was lost.")),
        };

        async Task WaitForConnectedAsync()
        {
            while (await states.MoveNextAsync())
            {
                await Assert.That(states.Current).IsNotEqualTo(DatabaseLinkConnectionState.Faulted);
                if (states.Current == DatabaseLinkConnectionState.Connected)
                {
                    return;
                }
            }

            await Assert.That(states.Current).IsEqualTo(DatabaseLinkConnectionState.Connected);
        }

        static async Task<DatabaseLinkMessage> ReadOperationAsync(ControlledLinkStream transport, CancellationToken cancellationToken)
        {
            while (true)
            {
                var message = await DatabaseLinkWire.ReadAsync(transport.PeerInput, true, cancellationToken);
                if (message.Kind != DatabaseLinkKind.Ping)
                {
                    return message;
                }

                await DatabaseLinkWire.WriteAsync(transport.PeerOutput, DatabaseLinkKind.Pong, 0, 0, ReadOnlyMemory<byte>.Empty, cancellationToken);
            }
        }
    }

    /// <summary>Checks that disposing the link ends a submitted command without reporting a lost connection.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisposalEndsSubmittedCommand()
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream();
        var client = await stream.OpenAsync(deadline.Token);
        await using var link = new ReconnectingDatabaseLink(_ => Task.FromResult(client));
        var command = link.ExecuteAsync(WriteOperation, deadline.Token);
        _ = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await link.DisposeAsync();
        var failure = await Assert.That(async () => await command).Throws<Exception>();
        await Assert.That(failure is OperationCanceledException or ObjectDisposedException).IsTrue();
    }

    /// <summary>Checks that a query which the server ends is not subscribed again.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CompletedQueryEndsWithoutReconnect()
    {
        using var deadline = Deadline();
        using var enumeration = new CancellationTokenSource();
        await using var stream = new ControlledLinkStream();
        var client = await stream.OpenAsync(deadline.Token);
        await using var link = new ReconnectingDatabaseLink(_ => Task.FromResult(client));
        await using var watch = link.WatchQueryAsync("read", deadline.Token).GetAsyncEnumerator(enumeration.Token);
        var pending = watch.MoveNextAsync().AsTask();
        var request = await DatabaseLinkWire.ReadAsync(stream.PeerInput, true, deadline.Token);
        await DatabaseLinkWire.WriteAsync(stream.PeerOutput, DatabaseLinkKind.Completed, request.Id, 0, ReadOnlyMemory<byte>.Empty, deadline.Token);
        await Assert.That(await pending).IsFalse();
        await Assert.That(client.Completion.IsCompleted).IsFalse();
    }

    /// <summary>Checks that an invalid message ends the link for every caller, also after it was connected.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task InvalidMessageFaultsConnectedLink()
    {
        using var deadline = Deadline();
        await using var stream = new ControlledLinkStream();
        var client = await stream.OpenAsync(deadline.Token);
        var attempts = 0;
        await using var link = new ReconnectingDatabaseLink(token =>
        {
            _ = Interlocked.Increment(ref attempts);
            return Task.FromResult(client);
        });
        var states = new RecordingObserver<DatabaseLinkConnectionState>();
        using var subscription = link.ConnectionState.Subscribe(states);
        await WaitForStateAsync(states, DatabaseLinkConnectionState.Connected, deadline.Token);
        await DatabaseLinkFrame.WriteAsync(stream.PeerOutput, new byte[1], deadline.Token);
        await WaitForStateAsync(states, DatabaseLinkConnectionState.Faulted, deadline.Token);
        await Assert.That(async () => await link.ExecuteAsync("read", deadline.Token)).Throws<InvalidDataException>();
        await Assert.That(attempts).IsEqualTo(1);
    }

    /// <summary>Checks that a disposal during the retry delay ends it, and that late observers see the final state.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisposalEndsRetryDelay()
    {
        using var deadline = Deadline();
        using var enumeration = new CancellationTokenSource();
        var link = new ReconnectingDatabaseLink(static _ => Task.FromException<DatabaseLinkClient>(new IOException("Offline.")));

        // The first failed attempt has finished before the constructor returns, so the link is waiting for its next attempt.
        await link.DisposeAsync().AsTask().WaitAsync(deadline.Token);
        var states = new List<DatabaseLinkConnectionState>();
        await foreach (var state in link.WatchStateAsync(deadline.Token).WithCancellation(enumeration.Token))
        {
            states.Add(state);
        }

        await Assert.That(states).HasSingleItem();
        await Assert.That(states[0]).IsEqualTo(DatabaseLinkConnectionState.Disposed);
    }

    /// <summary>Creates a bounded test deadline.</summary>
    /// <returns>Thirty-second deadline.</returns>
    private static CancellationTokenSource Deadline() => new(TimeSpan.FromSeconds(TimeoutSeconds));

    /// <summary>Waits for one requested lifecycle transition.</summary>
    /// <param name="observer">Lifecycle receiver.</param>
    /// <param name="state">Required state.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Completion when the state arrives.</returns>
    private static async Task WaitForStateAsync(RecordingObserver<DatabaseLinkConnectionState> observer, DatabaseLinkConnectionState state, CancellationToken token)
    {
        while (true)
        {
            if (await observer.Values.Reader.ReadAsync(token) == state)
            {
                return;
            }
        }
    }

    /// <summary>Negotiates a test stream, accepts one command, and drops its response.</summary>
    /// <param name="stream">Server-owned test transport.</param>
    /// <param name="database">Database in which the accepted command commits.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Server completion.</returns>
    private static async Task AcceptCommandAndDropResponseAsync(Stream stream, Database database, CancellationToken token)
    {
        _ = await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumLength, token);
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(token);
        await Assert.That(async () => await DatabaseLinkSession.ServeAsync(
            stream,
            static (name, observing, _) => ValueTask.FromResult(name == WriteOperation && !observing),
            async (name, cancellation) =>
            {
                await Assert.That(name).IsEqualTo(WriteOperation);
                _ = await database.ExecuteSqlAsync("INSERT INTO committed_commands VALUES (1)", cancellation);

                // Stop the server after commit but before the session can write the result frame.
                await connection.CancelAsync();
                return [];
            },
            static (_, _) => AsyncEnumerable.Empty<DatabaseLinkUpdate>(),
            connection.Token)).Throws<OperationCanceledException>();
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Captures lifecycle notifications without timing-based polling.</summary>
    /// <typeparam name="T">Event or query snapshot type.</typeparam>
    private sealed class RecordingObserver<T> : IObserver<T>
    {
        /// <summary>Gets captured lifecycle notifications.</summary>
        internal Channel<T> Values { get; } = Channel.CreateUnbounded<T>();

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => Values.Writer.TryComplete();

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => Values.Writer.TryComplete(error);

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void OnNext(T value) => Values.Writer.TryWrite(value);
    }
}
