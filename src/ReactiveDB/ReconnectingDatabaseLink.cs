// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace ReactiveDB;

/// <summary>Shares a physical link and restores query subscriptions after transport failure.</summary>
/// <remarks>Commands are submitted once and are never replayed; an interrupted command may have committed remotely.</remarks>
[DebuggerDisplay("State = {_state}")]
public sealed class ReconnectingDatabaseLink : IAsyncDisposable
{
    /// <summary>Seconds after which a connection counts as stable, so that its loss starts a new series of attempts.</summary>
    private const int StableConnectionSeconds = 10;

    /// <summary>Seconds after which an unanswered connection attempt is canceled and repeated.</summary>
    private const int AttemptLimitSeconds = 30;

    /// <summary>Creates fresh physical clients.</summary>
    private readonly Func<CancellationToken, Task<DatabaseLinkClient>> _connect;

    /// <summary>Longest duration of one connection attempt.</summary>
    private readonly TimeSpan _attemptLimit;

    /// <summary>Cancels connection management and active operations.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>Token retained safely after source disposal.</summary>
    private readonly CancellationToken _lifetimeToken;

    /// <summary>Protects connection publication and lifecycle observers.</summary>
    private readonly Lock _sync = new();

    /// <summary>Independent lifecycle delivery queues.</summary>
    private readonly List<Channel<DatabaseLinkConnectionState>> _states = [];

    /// <summary>Owns the physical connection lifecycle.</summary>
    private readonly Task _runner;

    /// <summary>Publishes the next usable physical connection.</summary>
    private TaskCompletionSource<Connection> _ready = NewReady();

    /// <summary>Latest lifecycle state.</summary>
    private DatabaseLinkConnectionState _state;

    /// <summary>Prevents operations after disposal starts.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ReconnectingDatabaseLink"/> class.</summary>
    /// <param name="connect">Creates a fresh authenticated reactive client for each connection attempt. Its token is canceled after 30 seconds without a client, and the attempt is repeated.</param>
    public ReconnectingDatabaseLink(Func<CancellationToken, Task<DatabaseLinkClient>> connect)
        : this(connect, TimeSpan.FromSeconds(AttemptLimitSeconds))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ReconnectingDatabaseLink"/> class.</summary>
    /// <param name="connect">Creates a fresh authenticated reactive client for each connection attempt.</param>
    /// <param name="attemptLimit">Longest duration of one connection attempt.</param>
    internal ReconnectingDatabaseLink(Func<CancellationToken, Task<DatabaseLinkClient>> connect, TimeSpan attemptLimit)
    {
        ArgumentNullException.ThrowIfNull(connect);
        _connect = connect;
        _attemptLimit = attemptLimit;
        _lifetimeToken = _lifetime.Token;
        ConnectionState = WatchStateAsync().ToSignal();
        _runner = RunAsync();
    }

    /// <summary>Gets the current connection state followed by subsequent lifecycle changes.</summary>
    public IObservable<DatabaseLinkConnectionState> ConnectionState { get; }

    /// <summary>Watches a registered query, receiving a fresh initial snapshot after each reconnect.</summary>
    /// <param name="operation">Registered query name.</param>
    /// <param name="cancellationToken">Cancels only this observation.</param>
    /// <returns>Versioned results; versions may restart when a server is replaced.</returns>
    public IAsyncEnumerable<QueryObservation> WatchQueryAsync(string operation, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        return WatchCoreAsync(operation, cancellationToken);
    }

    /// <summary>Observes a registered query across transport reconnections.</summary>
    /// <param name="operation">Registered query name.</param>
    /// <param name="cancellationToken">Observation cancellation.</param>
    /// <returns>A cold query observation sharing the physical connection.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<QueryObservation> ObserveQuery(string operation, CancellationToken cancellationToken) =>
        WatchQueryAsync(operation, cancellationToken).ToSignal(cancellationToken);

    /// <summary>Executes an operation once without retrying or replaying it.</summary>
    /// <param name="operation">Registered operation name.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <returns>The operation response.</returns>
    /// <exception cref="IOException">The connection was lost. A command may have committed, so reconcile its outcome before sending another.</exception>
    /// <exception cref="InvalidDataException">The server violated the protocol, which ends this link. A submitted command may have committed.</exception>
    /// <exception cref="OperationCanceledException">The caller stopped waiting. The message says when the command was already sent and may have committed.</exception>
    public async Task<byte[]> ExecuteAsync(string operation, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken);
        var connection = await GetConnectionAsync(linked.Token).ConfigureAwait(false);
        try
        {
            return await connection.Client.ExecuteAsync(operation, linked.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (!linked.IsCancellationRequested && IsConnectionLost(error))
        {
            Break(connection, error);

            // The message of the client says whether the operation was sent before the loss.
            throw new IOException(error.Message, error);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        await _lifetime.CancelAsync().ConfigureAwait(false);
        await _runner.ConfigureAwait(false);
        _lifetime.Dispose();
        SetState(DatabaseLinkConnectionState.Disposed);
        lock (_sync)
        {
            foreach (var channel in _states)
            {
                _ = channel.Writer.TryComplete();
            }
        }
    }

    /// <summary>Counts the failed attempts that the next delay is based on.</summary>
    /// <param name="attempt">Failures since the last stable connection.</param>
    /// <param name="connected">How long the failed connection was usable, or zero.</param>
    /// <returns>Zero after a stable connection, so that an early outage does not slow later recoveries.</returns>
    internal static int PrecedingFailures(int attempt, TimeSpan connected) => connected >= TimeSpan.FromSeconds(StableConnectionSeconds) ? 0 : attempt;

    /// <summary>Calculates bounded exponential backoff with independent jitter.</summary>
    /// <param name="attempt">Number of preceding failed attempts.</param>
    /// <returns>Between 75 and 100 percent of a delay capped at five seconds. Clients stay spread out at the cap too.</returns>
    internal static TimeSpan RetryDelay(int attempt)
    {
        const int maximumDelayMilliseconds = 5000;
        const int initialDelayMilliseconds = 100;
        const int maximumExponent = 6;
        const int exponentBase = 2;
        const int jitterMinimum = 75;
        const int jitterMaximum = 101;
        const double percentScale = 100;
        var jitter = System.Security.Cryptography.RandomNumberGenerator.GetInt32(jitterMinimum, jitterMaximum) / percentScale;
        return TimeSpan.FromMilliseconds(Math.Min(maximumDelayMilliseconds, initialDelayMilliseconds * Math.Pow(exponentBase, Math.Min(attempt, maximumExponent))) * jitter);
    }

    /// <summary>Replays the current state and streams later transitions.</summary>
    /// <param name="cancellationToken">Observer cancellation.</param>
    /// <returns>Lifecycle state changes.</returns>
    internal async IAsyncEnumerable<DatabaseLinkConnectionState> WatchStateAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // Bound the history retained for a stalled UI observer during repeated outages.
        const int stateCapacity = 16;
        var channel = Channel.CreateBounded<DatabaseLinkConnectionState>(new BoundedChannelOptions(stateCapacity) { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });
        lock (_sync)
        {
            _ = channel.Writer.TryWrite(_state);
            if (_disposed)
            {
                _ = channel.Writer.TryComplete();
            }
            else
            {
                _states.Add(channel);
            }
        }

        try
        {
            await foreach (var state in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return state;
            }
        }
        finally
        {
            lock (_sync)
            {
                _ = _states.Remove(channel);
            }
        }
    }

    /// <summary>Creates an asynchronously continued connection promise.</summary>
    /// <returns>A fresh connection promise.</returns>
    private static TaskCompletionSource<Connection> NewReady() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Identifies recoverable transport failures, excluding protocol failures.</summary>
    /// <param name="error">Observed failure.</param>
    /// <returns>Whether reconnection is appropriate.</returns>
    private static bool IsTransportFailure(Exception error) => error is SocketException or IOException or TimeoutException or OperationCanceledException;

    /// <summary>Identifies the loss of a physical client, which the supervisor may already have disposed.</summary>
    /// <param name="error">Observed failure.</param>
    /// <returns>Whether the operation can continue only on another connection.</returns>
    private static bool IsConnectionLost(Exception error) => error is IOException or ObjectDisposedException;

    /// <summary>Streams query observations across connection generations.</summary>
    /// <param name="operation">Registered query name.</param>
    /// <param name="cancellationToken">Observation cancellation.</param>
    /// <returns>Materialized query snapshots.</returns>
    private async IAsyncEnumerable<QueryObservation> WatchCoreAsync(string operation, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken);
        while (true)
        {
            var connection = await GetConnectionAsync(linked.Token).ConfigureAwait(false);
            await using var cursor = connection.Client.WatchQueryAsync(operation, linked.Token).GetAsyncEnumerator(linked.Token);
            while (await MoveNextAsync(cursor, connection, linked.Token).ConfigureAwait(false))
            {
                yield return cursor.Current;
            }

            if (!connection.Broken.Task.IsCompleted)
            {
                yield break;
            }
        }
    }

    /// <summary>Waits for the shared connection without canceling its creation.</summary>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>The shared physical connection.</returns>
    private async Task<Connection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        Task<Connection> ready;
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ready = _ready.Task;
        }

        return await ready.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Connects and monitors one physical client at a time.</summary>
    /// <returns>Lifecycle completion.</returns>
    /// <exception cref="EndOfStreamException">The transport closes without a failure.</exception>
    private async Task RunAsync()
    {
        var attempt = 0;
        while (!_lifetime.IsCancellationRequested)
        {
            Connection? connection = null;
            var connected = 0L;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken);
            try
            {
                SetState(attempt == 0 ? DatabaseLinkConnectionState.Connecting : DatabaseLinkConnectionState.Reconnecting);
                limit.CancelAfter(_attemptLimit);
                var client = await _connect(limit.Token).ConfigureAwait(false);
                limit.CancelAfter(Timeout.InfiniteTimeSpan);
                connection = new(client);
                connected = Stopwatch.GetTimestamp();
                _lifetimeToken.ThrowIfCancellationRequested();
                await MonitorAsync(connection).ConfigureAwait(false);
                throw new EndOfStreamException("The database link transport ended.");
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                break;
            }
            catch (Exception error) when (IsTransportFailure(error))
            {
                Break(connection, error);

                SetState(DatabaseLinkConnectionState.Reconnecting);
            }
            catch (Exception error)
            {
                Fail(error);
                return;
            }
            finally
            {
                if (connection is not null)
                {
                    await connection.Client.DisposeAsync().ConfigureAwait(false);
                }
            }

            attempt = PrecedingFailures(attempt, connection is null ? TimeSpan.Zero : Stopwatch.GetElapsedTime(connected));
            var delay = RetryDelay(attempt);
            attempt++;
            try
            {
                await Task.Delay(delay, _lifetimeToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                break;
            }
        }

        lock (_sync)
        {
            _ = _ready.TrySetCanceled(_lifetimeToken);
        }
    }

    /// <summary>Publishes and monitors a physical connection.</summary>
    /// <param name="connection">Physical connection generation.</param>
    /// <returns>Transport completion, which fails when the transport was lost.</returns>
    private async Task MonitorAsync(Connection connection)
    {
        lock (_sync)
        {
            _ = _ready.TrySetResult(connection);
        }

        SetState(DatabaseLinkConnectionState.Connected);
        var ended = await Task.WhenAny(connection.Client.Completion, connection.Broken.Task).WaitAsync(_lifetimeToken).ConfigureAwait(false);
        await ended.ConfigureAwait(false);
    }

    /// <summary>Publishes an unrecoverable connection failure.</summary>
    /// <param name="error">Terminal failure.</param>
    private void Fail(Exception error)
    {
        lock (_sync)
        {
            if (_ready.Task.IsCompletedSuccessfully)
            {
                _ready = NewReady();
            }

            _ = _ready.TrySetException(error);
            _ = _ready.Task.Exception;
        }

        SetState(DatabaseLinkConnectionState.Faulted);
    }

    /// <summary>Invalidates only the failed generation and wakes its monitor.</summary>
    /// <param name="connection">Failed generation.</param>
    /// <param name="error">Transport failure.</param>
    private void Break(Connection? connection, Exception error)
    {
        if (connection is null)
        {
            return;
        }

        lock (_sync)
        {
            if (_ready.Task.IsCompletedSuccessfully && ReferenceEquals(_ready.Task.Result, connection))
            {
                _ready = NewReady();
            }

            _ = connection.Broken.TrySetException(error);
            _ = connection.Broken.Task.Exception;
        }
    }

    /// <summary>Reads an observation or marks a disconnected generation for retry.</summary>
    /// <param name="cursor">Query cursor.</param>
    /// <param name="connection">Physical connection generation.</param>
    /// <param name="cancellationToken">Observation cancellation.</param>
    /// <returns>Whether an observation is available.</returns>
    private async Task<bool> MoveNextAsync(IAsyncEnumerator<QueryObservation> cursor, Connection connection, CancellationToken cancellationToken)
    {
        try
        {
            return await cursor.MoveNextAsync().ConfigureAwait(false);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && IsConnectionLost(error))
        {
            Break(connection, error);
            return false;
        }
    }

    /// <summary>Publishes a lifecycle transition to every current observer.</summary>
    /// <param name="state">New state.</param>
    private void SetState(DatabaseLinkConnectionState state)
    {
        lock (_sync)
        {
            if (_state == state)
            {
                return;
            }

            _state = state;
            foreach (var channel in _states)
            {
                _ = channel.Writer.TryWrite(state);
            }
        }
    }

    /// <summary>A physical client and its explicit failure signal.</summary>
    /// <param name="Client">Physical client.</param>
    private sealed record Connection(DatabaseLinkClient Client)
    {
        /// <summary>Gets the signal of a transport failure detected by an operation.</summary>
        internal TaskCompletionSource Broken { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
