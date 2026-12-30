// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace ReactiveDB;

/// <summary>Multiplexed observations and commands on an authenticated transport.</summary>
public sealed partial class DatabaseLinkClient
{
    /// <summary>Reactive protocol version.</summary>
    private const byte ReactiveVersion = 1;

    /// <summary>Seconds permitted without a server message.</summary>
    private const int HeartbeatTimeoutSeconds = 100;

    /// <summary>Seconds between idle heartbeat requests.</summary>
    private const int HeartbeatIntervalSeconds = 30;

    /// <summary>Commands without an answer that a server accepts at once. Later callers wait before their command is sent.</summary>
    private const int MaximumCommands = 32;

    /// <summary>Seconds retained for an unanswered command after its caller stops waiting.</summary>
    private const int AbandonedCommandTimeoutSeconds = 100;

    /// <summary>Distance between identifiers in each command or subscription namespace.</summary>
    private const int CorrelationStride = 2;

    /// <summary>Ends every report about a command whose outcome is unknown.</summary>
    private const string Uncertainty = "The operation may have completed on the server.";

    /// <summary>Seconds in which an orderly end of a WebSocket must be confirmed.</summary>
    private const int CloseTimeoutSeconds = 2;

    /// <summary>Stops connection background workers.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>Active subscriptions by identifier.</summary>
    private readonly ConcurrentDictionary<int, Watch> _subscriptions = new();

    /// <summary>Submitted commands without an answer, including those whose caller has stopped waiting.</summary>
    private readonly ConcurrentDictionary<int, TaskCompletionSource<DatabaseLinkMessage>> _requests = new();

    /// <summary>Holds one entry for each submitted command until its answer arrives. It has no resources to release.</summary>
    private readonly Channel<int> _slots = Channel.CreateBounded<int>(MaximumCommands);

    /// <summary>Token retained safely after source disposal.</summary>
    private readonly CancellationToken _lifetimeToken;

    /// <summary>Signals that the receiver has read its last frame.</summary>
    private readonly TaskCompletionSource _receiveEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Signals that the close owner has released the transport.</summary>
    private readonly TaskCompletionSource _transportClosed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Publishes a local close before it cancels outstanding operations.</summary>
    private readonly TaskCompletionSource _closing = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Lets concurrent disposers wait for the owner to finish.</summary>
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Indicates successful protocol negotiation.</summary>
    private bool _reactive;

    /// <summary>Monotonic connection correlation counter.</summary>
    private int _nextId;

    /// <summary>Highest issued odd subscription identifier. Allocation holds the writer gate.</summary>
    private int _nextSubscriptionId;

    /// <summary>First receive failure, recorded before pending senders are canceled.</summary>
    private volatile Exception? _failure;

    /// <summary>Protects repeated disposal.</summary>
    private int _disposed;

    /// <summary>Claims transport shutdown exactly once.</summary>
    private int _transportClosing;

    /// <summary>Owned receive worker.</summary>
    private Task _completion = Task.CompletedTask;

    /// <summary>Signals that the connection can no longer be used.</summary>
    private Task _connectionEnd = Task.CompletedTask;

    /// <summary>Owned heartbeat worker.</summary>
    private Task _heartbeat = Task.CompletedTask;

    /// <summary>Gets transport completion for connection supervision.</summary>
    internal Task Completion => _connectionEnd;

    /// <summary>Connects a mutually authenticated reactive link using online revocation checks.</summary>
    /// <param name="transport">Owned transport.</param>
    /// <param name="targetHost">Expected server name.</param>
    /// <param name="certificate">Client identity.</param>
    /// <param name="trustedRoots">Optional trust roots.</param>
    /// <param name="cancellationToken">Connection cancellation.</param>
    /// <returns>The negotiated client.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Task<DatabaseLinkClient> ConnectReactiveAsync(
        Stream transport,
        string targetHost,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        CancellationToken cancellationToken) =>
        ConnectReactiveAsync(transport, targetHost, certificate, trustedRoots, X509RevocationMode.Online, cancellationToken);

    /// <summary>Connects a mutually authenticated reactive link.</summary>
    /// <param name="transport">Owned transport.</param>
    /// <param name="targetHost">Expected server name.</param>
    /// <param name="certificate">Client identity.</param>
    /// <param name="trustedRoots">Optional trust roots.</param>
    /// <param name="revocationMode">Certificate revocation policy.</param>
    /// <param name="cancellationToken">Connection cancellation.</param>
    /// <returns>The negotiated client.</returns>
    public static async Task<DatabaseLinkClient> ConnectReactiveAsync(
        Stream transport,
        string targetHost,
        X509Certificate2 certificate,
        X509Certificate2Collection? trustedRoots,
        X509RevocationMode revocationMode,
        CancellationToken cancellationToken)
    {
        var stream = await DatabaseLinkTls.ConnectAsync(transport, targetHost, certificate, trustedRoots, revocationMode, cancellationToken).ConfigureAwait(false);
        return await OpenReactiveAsync(stream, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Watches versioned results for an allowlisted query operation.</summary>
    /// <param name="operation">Registered query operation name.</param>
    /// <param name="cancellationToken">Subscription cancellation.</param>
    /// <returns>A cold stream retaining only the latest pending result.</returns>
    /// <exception cref="NotSupportedException">The connection uses the sequential protocol.</exception>
    /// <exception cref="InvalidOperationException">The subscription identifier space has been exhausted.</exception>
    public async IAsyncEnumerable<QueryObservation> WatchQueryAsync(string operation, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        DatabaseLinkFrame.ValidateName(operation);
        if (!_reactive)
        {
            throw new NotSupportedException("Connect using ConnectReactiveAsync to watch queries.");
        }

        var id = 0;
        var channel = Channel.CreateBounded<QueryObservation>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = true,
            AllowSynchronousContinuations = false,
        });
        var entered = false;
        try
        {
            await EnterAsync(cancellationToken).ConfigureAwait(false);
            entered = true;
            if (_nextSubscriptionId == int.MaxValue)
            {
                entered = false;
                _ = _gate.Release();
                throw new InvalidOperationException("The connection subscription identifier space is exhausted.");
            }

            id = PositiveId(_nextSubscriptionId + CorrelationStride);
            _subscriptions[id] = new(channel.Writer);
            Volatile.Write(ref _nextSubscriptionId, id);

            // A canceled caller stops waiting, but the shared connection keeps a complete frame.
            if (await WriteAsync(DatabaseLinkKind.Subscribe, id, Encoding.ASCII.GetBytes(operation)).WaitAsync(cancellationToken).ConfigureAwait(false) is not null)
            {
                throw Closed(null);
            }

            await foreach (var observation in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return observation;
            }
        }
        finally
        {
            _ = _subscriptions.TryRemove(id, out _);
            if (entered)
            {
                // A peer that stopped reading must not delay the consumer. Writer order keeps this frame behind the subscription.
                _ = NotifyAsync(DatabaseLinkKind.Unsubscribe, id);
            }
        }
    }

    /// <summary>Observes an allowlisted query; each subscription owns its server query.</summary>
    /// <param name="operation">Registered query operation name.</param>
    /// <param name="cancellationToken">Subscription cancellation.</param>
    /// <returns>A cold signal of versioned results.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IObservable<QueryObservation> ObserveQuery(string operation, CancellationToken cancellationToken) =>
        WatchQueryAsync(operation, cancellationToken).ToSignal(cancellationToken);

    /// <summary>Upgrades an already authenticated owned transport.</summary>
    /// <param name="stream">Authenticated owned stream.</param>
    /// <param name="cancellationToken">Negotiation cancellation.</param>
    /// <returns>The negotiated client.</returns>
    /// <exception cref="NotSupportedException">The server rejects reactive negotiation.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task<DatabaseLinkClient> OpenReactiveAsync(Stream stream, CancellationToken cancellationToken) =>
        OpenReactiveAsync(stream, TimeSpan.FromSeconds(HeartbeatIntervalSeconds), TimeSpan.FromSeconds(HeartbeatTimeoutSeconds), cancellationToken);

    /// <summary>Negotiates reactive mode with a bounded idle interval and response deadline.</summary>
    /// <param name="stream">Authenticated owned stream.</param>
    /// <param name="interval">Interval between heartbeat probes.</param>
    /// <param name="timeout">Maximum time to receive the next complete response.</param>
    /// <param name="cancellationToken">Connection deadline.</param>
    /// <param name="timeProvider">Connection clock, or null for system time.</param>
    /// <param name="lastSubscriptionId">Last issued subscription identifier. A new connection starts at minus one.</param>
    /// <returns>The negotiated client.</returns>
    /// <exception cref="NotSupportedException">The server declined the capability.</exception>
    internal static async Task<DatabaseLinkClient> OpenReactiveAsync(
        Stream stream,
        TimeSpan interval,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        TimeProvider? timeProvider = null,
        int lastSubscriptionId = -1)
    {
        try
        {
            await DatabaseLinkFrame.WriteAsync(stream, DatabaseLinkFrame.Request("reactivedb.subscribe"), cancellationToken).ConfigureAwait(false);
            var response = await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumLength, cancellationToken).ConfigureAwait(false);
            if (response.Length != 2 || response[0] != 0 || response[1] != ReactiveVersion)
            {
                throw new NotSupportedException("The server does not support reactive database links.");
            }

            var client = new DatabaseLinkClient(stream, timeProvider) { _reactive = true, _nextSubscriptionId = lastSubscriptionId };
            client._completion = client.ReceiveAsync(timeout);
            client._connectionEnd = Task.WhenAny(client._completion, client._closing.Task).Unwrap();
            client._heartbeat = client.HeartbeatAsync(interval);
            return client;
        }
        catch (Exception error)
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            return await Task.FromException<DatabaseLinkClient>(error).ConfigureAwait(false);
        }
    }

    /// <summary>Rejects identifiers of a connection that has used all of them.</summary>
    /// <param name="id">Allocated identifier.</param>
    /// <returns>The positive identifier.</returns>
    /// <exception cref="InvalidOperationException">All positive request identifiers have been used.</exception>
    internal static int PositiveId(int id) =>
        id > 0 ? id : throw new InvalidOperationException("The connection request identifier space is exhausted.");

    /// <summary>Materializes immutable row maps from the bounded JSON frame.</summary>
    /// <param name="version">Committed server version.</param>
    /// <param name="payload">JSON row array.</param>
    /// <returns>The immutable query result.</returns>
    /// <exception cref="InvalidDataException">The payload is not an array of row objects.</exception>
    private static QueryObservation DecodeObservation(long version, byte[] payload)
    {
        using var json = JsonDocument.Parse(payload);
        var rows = ImmutableArray.CreateBuilder<ImmutableDictionary<string, object?>>();
        if (json.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("Link rows must be a JSON array.");
        }

        foreach (var row in json.RootElement.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("Link rows must be JSON objects.");
            }

            var values = ImmutableDictionary.CreateBuilder<string, object?>();
            foreach (var property in row.EnumerateObject())
            {
                values[property.Name] = DecodeValue(property.Value);
            }

            rows.Add(values.ToImmutable());
        }

        return new(version, rows.ToImmutable());
    }

    /// <summary>Preserves JSON scalar types without retaining a disposed document.</summary>
    /// <param name="value">JSON scalar or nested value.</param>
    /// <returns>The materialized scalar value.</returns>
    private static object? DecodeValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
        JsonValueKind.Number => value.GetDouble(),
        _ => value.Clone(),
    };

    /// <summary>Converts terminal response kinds to public operation errors.</summary>
    /// <param name="kind">Terminal response code.</param>
    /// <returns>The operation error, or null for a result or completion.</returns>
    private static Exception? MessageError(DatabaseLinkKind kind) => kind switch
    {
        DatabaseLinkKind.Completed or DatabaseLinkKind.Result => null,
        DatabaseLinkKind.Denied => new UnauthorizedAccessException("Link operation denied."),
        _ => new InvalidOperationException("Link operation failed."),
    };

    /// <summary>Separates lost connections from protocol violations, which must not be retried.</summary>
    /// <param name="error">Failure of the receive worker.</param>
    /// <returns>The failure reported to every consumer.</returns>
    private static Exception ReceiveFailure(Exception error) => error switch
    {
        OperationCanceledException => new IOException("The reactive link heartbeat timed out.", error),
        ObjectDisposedException => new IOException("The database link connection was lost.", error),
        _ => error,
    };

    /// <summary>Reports a caller that stopped waiting after its command was sent.</summary>
    /// <param name="error">Cancellation of the wait.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>The cancellation with its consequence.</returns>
    private static OperationCanceledException Abandoned(Exception error, CancellationToken cancellationToken) =>
        new($"The wait was canceled after the operation was sent. {Uncertainty}", error, cancellationToken);

    /// <summary>Reports a lost connection. The end of the transport keeps its own type.</summary>
    /// <param name="ending">Consequence for a submitted command, or an empty text.</param>
    /// <param name="cause">Transport failure.</param>
    /// <returns>The error for the caller.</returns>
    private static IOException LostConnection(string ending, Exception cause)
    {
        var message = $"The database link connection was lost.{ending}";
        return cause is EndOfStreamException ? new EndOfStreamException(message, cause) : new IOException(message, cause);
    }

    /// <summary>Reports a server that does not follow the protocol.</summary>
    /// <param name="ending">Consequence for a submitted command, or an empty text.</param>
    /// <param name="cause">Protocol violation.</param>
    /// <returns>The error for the caller.</returns>
    private static InvalidDataException InvalidAnswer(string ending, Exception cause) => new($"The database link received an invalid message.{ending}", cause);

    /// <summary>Allocates a unique positive connection correlation.</summary>
    /// <returns>The next positive identifier.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int NextId() => PositiveId(Interlocked.Add(ref _nextId, CorrelationStride));

    /// <summary>Submits one named operation once and waits for its answer.</summary>
    /// <param name="operation">Registered operation name.</param>
    /// <param name="cancellationToken">Request cancellation. After the submission it only ends the wait.</param>
    /// <returns>The response payload.</returns>
    private async Task<byte[]> ExecuteReactiveAsync(string operation, CancellationToken cancellationToken)
    {
        DatabaseLinkFrame.ValidateName(operation);
        var id = NextId();
        await EnterCommandAsync(id, cancellationToken).ConfigureAwait(false);
        var result = new TaskCompletionSource<DatabaseLinkMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _requests[id] = result;

        DatabaseLinkMessage? answer = null;
        Exception? failure;
        try
        {
            // The answer or the end of the connection removes the request. Its identifier stays known when the caller stops waiting.
            failure = await WriteAsync(DatabaseLinkKind.Execute, id, Encoding.ASCII.GetBytes(operation)).WaitAsync(cancellationToken).ConfigureAwait(false);
            if (failure is null)
            {
                answer = await result.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception error)
        {
            failure = error;
            if (error is OperationCanceledException && cancellationToken.IsCancellationRequested)
            {
                _ = ExpireAbandonedAsync(id, result.Task);
            }
        }

        if (answer is not { } message)
        {
            throw Uncertain(failure!, cancellationToken);
        }

        return MessageError(message.Kind) is { } refused ? throw refused : message.Payload;
    }

    /// <summary>Reserves a place among the commands of the connection, and then the writer.</summary>
    /// <param name="id">Allocated identifier.</param>
    /// <param name="cancellationToken">Caller cancellation. Nothing has been sent when it ends the wait.</param>
    /// <returns>Completion when the caller owns the writer.</returns>
    private async Task EnterCommandAsync(int id, CancellationToken cancellationToken)
    {
        await WaitTurnAsync(token => _slots.Writer.WriteAsync(id, token).AsTask(), cancellationToken).ConfigureAwait(false);
        try
        {
            await EnterAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            _ = _slots.Reader.TryRead(out _);
            throw;
        }
    }

    /// <summary>Waits for the writer gate, which <see cref="WriteAsync"/> releases.</summary>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Completion when the caller owns the writer.</returns>
    private async Task EnterAsync(CancellationToken cancellationToken)
    {
        await WaitTurnAsync(_gate.WaitAsync, cancellationToken).ConfigureAwait(false);
        LeaveWhenCancelled(cancellationToken);
    }

    /// <summary>Waits until the caller may continue, the caller gives up or the connection ends.</summary>
    /// <param name="wait">Starts the wait.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Completion of the wait.</returns>
    private async Task WaitTurnAsync(Func<CancellationToken, Task> wait, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken);
        try
        {
            await wait(linked.Token).ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw Closed(null);
        }
    }

    /// <summary>Writes with the lifetime of the connection and releases the writer gate.</summary>
    /// <param name="kind">Outgoing message code.</param>
    /// <param name="id">Correlation identifier.</param>
    /// <param name="payload">Message body.</param>
    /// <returns>The failure, or null. It is a result because its caller may have stopped waiting.</returns>
    private async Task<Exception?> WriteAsync(DatabaseLinkKind kind, int id, ReadOnlyMemory<byte> payload)
    {
        Exception? failure = null;
        try
        {
            _lifetimeToken.ThrowIfCancellationRequested();
            await DatabaseLinkWire.WriteAsync(_stream, kind, id, 0, payload, _lifetimeToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception error)
        {
            failure = error;
            EndConnection(Volatile.Read(ref _disposed) == 0 ? ReceiveFailure(error) : null);
        }
        finally
        {
            _ = _gate.Release();
        }

        await CloseTransportAsync(graceful: false).ConfigureAwait(false);
        return failure;
    }

    /// <summary>Releases all consumers immediately, including when transport disposal cannot wake its read.</summary>
    /// <param name="failure">First connection failure, or null during disposal.</param>
    private void EndConnection(Exception? failure)
    {
        if (failure is not null)
        {
            _ = Interlocked.CompareExchange(ref _failure, failure, null);
        }

        _lifetime.Cancel();
        foreach (var subscription in _subscriptions)
        {
            if (_subscriptions.TryRemove(subscription.Key, out var watch))
            {
                _ = watch.Results.TryComplete(_failure);
            }
        }

        foreach (var request in _requests)
        {
            if (!_requests.TryRemove(request.Key, out var waiter))
            {
                continue;
            }

            _ = waiter.TrySetException(_failure ?? new ObjectDisposedException(nameof(DatabaseLinkClient)));
            _ = waiter.Task.Exception;
            _ = _slots.Reader.TryRead(out _);
        }
    }

    /// <summary>Bounds abandoned reservations even while unrelated traffic keeps the connection alive.</summary>
    /// <param name="id">Abandoned command identifier.</param>
    /// <param name="answer">Completes when its reply arrives or the connection ends.</param>
    /// <returns>Completion when the reservation ends or its deadline faults the connection.</returns>
    private async Task ExpireAbandonedAsync(int id, Task answer)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken);
        var expiry = Task.Delay(TimeSpan.FromSeconds(AbandonedCommandTimeoutSeconds), _timeProvider, timer.Token);
        var completed = await Task.WhenAny(answer, expiry).ConfigureAwait(false);
        if (completed == expiry && !_lifetimeToken.IsCancellationRequested && _requests.ContainsKey(id))
        {
            EndConnection(new IOException("An abandoned link command did not receive an answer before its deadline."));
            await CloseTransportAsync(graceful: false).ConfigureAwait(false);
        }

        await timer.CancelAsync().ConfigureAwait(false);
    }

    /// <summary>Explains why the connection cannot be used, without reporting a cancellation that the caller never requested.</summary>
    /// <param name="outcome">What is unknown about a submitted command, or null when nothing was submitted.</param>
    /// <returns>The error for the caller.</returns>
    private Exception Closed(string? outcome)
    {
        var ending = outcome is null ? string.Empty : $" {outcome}";
        var failure = _failure;
        if (failure is null || (outcome is null && Volatile.Read(ref _disposed) != 0))
        {
            // A supervisor disposes a failed client at once. Its submitted commands still report the failure that ended the connection.
            return new ObjectDisposedException(nameof(DatabaseLinkClient), $"The database link client was disposed.{ending}");
        }

        return failure is IOException ? LostConnection(ending, failure) : InvalidAnswer(ending, failure);
    }

    /// <summary>Reports a submitted command without an answer. The server may have executed it.</summary>
    /// <param name="error">Reason why there is no answer.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>The error for the caller.</returns>
    private Exception Uncertain(Exception error, CancellationToken cancellationToken) => error is OperationCanceledException && cancellationToken.IsCancellationRequested
        ? Abandoned(error, cancellationToken)
        : Closed(Uncertainty);

    /// <summary>Sends a frame that nobody waits for. A lost connection is reported by the receive worker.</summary>
    /// <param name="kind">Outgoing message code.</param>
    /// <param name="id">Correlation identifier.</param>
    /// <returns>Completion, which never fails.</returns>
    private async Task NotifyAsync(DatabaseLinkKind kind, int id)
    {
        try
        {
            await _gate.WaitAsync(_lifetimeToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
        {
            // The connection has ended, which releases everything that the server held for it.
            return;
        }

        _ = await WriteAsync(kind, id, ReadOnlyMemory<byte>.Empty).ConfigureAwait(false);
    }

    /// <summary>Routes responses and closes all waiters on disconnect.</summary>
    /// <param name="timeout">Maximum time to receive a complete message.</param>
    /// <returns>Completion of the connection receive worker.</returns>
    private async Task ReceiveAsync(TimeSpan timeout)
    {
        try
        {
            while (true)
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_lifetimeToken);
                deadline.CancelAfter(timeout);
                var message = await DatabaseLinkWire.ReadAsync(_stream, false, deadline.Token).ConfigureAwait(false);
                Dispatch(message);
            }
        }
        catch (Exception) when (Volatile.Read(ref _disposed) != 0)
        {
            // Disposal ends the transport while the receiver runs.
        }
        catch (Exception exception)
        {
            _ = Interlocked.CompareExchange(ref _failure, ReceiveFailure(exception), null);
        }

        EndConnection(_failure);
        var failure = _failure;
        _ = _receiveEnded.TrySetResult();
        await CloseTransportAsync(graceful: _stream is DatabaseLinkWebSocketStream { CloseReceived: true }).ConfigureAwait(false);
        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }
    }

    /// <summary>Dispatches one validated response to its consumer. Late answers for ended subscriptions have none.</summary>
    /// <param name="message">Validated server response.</param>
    /// <exception cref="InvalidDataException">The response does not fit the state of its request.</exception>
    private void Dispatch(DatabaseLinkMessage message)
    {
        if (message.Kind == DatabaseLinkKind.Pong)
        {
            return;
        }

        if ((message.Id & 1) == 0)
        {
            AnswerCommand(message);
        }
        else if (_subscriptions.TryGetValue(message.Id, out var watch))
        {
            Deliver(watch, message);
        }
        else if (message.Id > Volatile.Read(ref _nextSubscriptionId) || message.Kind == DatabaseLinkKind.Result)
        {
            throw new InvalidDataException("The server answered an unknown or completed link request.");
        }
    }

    /// <summary>Completes a submitted command and gives its place to the next one.</summary>
    /// <param name="message">Response with the identifier of the command.</param>
    /// <exception cref="InvalidDataException">The response belongs to a subscription. The outcome of the command is unknown.</exception>
    private void AnswerCommand(DatabaseLinkMessage message)
    {
        if (message.Kind is not (DatabaseLinkKind.Result or DatabaseLinkKind.Denied or DatabaseLinkKind.Error))
        {
            throw new InvalidDataException("The server answered a link operation with a message for subscriptions.");
        }

        if (!_requests.TryRemove(message.Id, out var request))
        {
            throw new InvalidDataException("The server answered an unknown or completed link request.");
        }

        _ = _slots.Reader.TryRead(out _);
        _ = request.TrySetResult(message);
    }

    /// <summary>Delivers rows to a subscription, or ends it.</summary>
    /// <param name="watch">Active subscription.</param>
    /// <param name="message">Response with its identifier.</param>
    /// <exception cref="InvalidDataException">The rows do not start with one snapshot, or the response belongs to a command.</exception>
    private void Deliver(Watch watch, DatabaseLinkMessage message)
    {
        if (message.Kind is DatabaseLinkKind.Denied or DatabaseLinkKind.Error or DatabaseLinkKind.Completed)
        {
            _ = _subscriptions.TryRemove(message.Id, out _);
            _ = watch.Results.TryComplete(MessageError(message.Kind));
            return;
        }

        if (message.Kind != (watch.HasSnapshot ? DatabaseLinkKind.Update : DatabaseLinkKind.Snapshot))
        {
            throw new InvalidDataException("A link subscription must receive one snapshot and then updates.");
        }

        watch.HasSnapshot = true;
        _ = watch.Results.TryWrite(DecodeObservation(message.Version, message.Payload));
    }

    /// <summary>Keeps idle connections alive.</summary>
    /// <param name="interval">Time between probes.</param>
    /// <returns>Completion when the connection stops.</returns>
    private async Task HeartbeatAsync(TimeSpan interval)
    {
        try
        {
            using var timer = new PeriodicTimer(interval);
            while (true)
            {
                _ = await timer.WaitForNextTickAsync(_lifetimeToken).ConfigureAwait(false);
                await NotifyAsync(DatabaseLinkKind.Ping, 0).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // The connection ended.
        }
    }

    /// <summary>Stops transport workers and wakes outstanding consumers.</summary>
    /// <returns>Completion when owned connection resources are released.</returns>
    private async Task CloseAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            await _closed.Task.ConfigureAwait(false);
            return;
        }

        try
        {
            if (_failure is null)
            {
                // A supervisor must see the clean end before any interrupted operation reports disposal.
                _ = _closing.TrySetResult();
                await _connectionEnd.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }

            await CloseWorkersAsync().ConfigureAwait(false);
            _ = _closed.TrySetResult();
        }
        catch (Exception error)
        {
            _ = _closed.TrySetException(error);
            _ = _closed.Task.Exception;
            throw;
        }
    }

    /// <summary>Releases transport and waits for the workers that use it.</summary>
    /// <returns>Completion when the client resources are released.</returns>
    private async Task CloseWorkersAsync()
    {
        await CloseTransportAsync(graceful: true).ConfigureAwait(false);
        try
        {
            await Task.WhenAll(_completion, _heartbeat).ConfigureAwait(false);
        }
        catch (Exception) when (_completion.IsFaulted)
        {
            // Completion remains faulted for connection supervision.
        }

        await _connectionEnd.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (_reactive)
        {
            await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        _gate.Dispose();
        _lifetime.Dispose();
    }

    /// <summary>Closes the transport once, with other shutdown paths joining its owner.</summary>
    /// <param name="graceful">Whether to attempt the WebSocket closing handshake.</param>
    /// <returns>Completion when the transport is released.</returns>
    private async Task CloseTransportAsync(bool graceful)
    {
        if (Interlocked.Exchange(ref _transportClosing, 1) != 0)
        {
            await _transportClosed.Task.ConfigureAwait(false);
            return;
        }

        var entered = false;
        try
        {
            if (_stream is DatabaseLinkWebSocketStream socket)
            {
                entered = graceful && await FinishAsync(socket).ConfigureAwait(false);
                socket.ReleaseTransport();
            }
            else
            {
                await _stream.DisposeAsync().ConfigureAwait(false);
            }
        }
        finally
        {
            EndConnection(_failure);
            if (entered)
            {
                _ = _gate.Release();
            }

            _ = _transportClosed.TrySetResult();
        }
    }

    /// <summary>Sends the close message behind the last frame and waits for the end of the server, both within a time limit.</summary>
    /// <param name="socket">Open WebSocket transport.</param>
    /// <returns>Whether the caller owns the writer gate.</returns>
    private async Task<bool> FinishAsync(DatabaseLinkWebSocketStream socket)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(CloseTimeoutSeconds), _timeProvider);
        var entering = _gate.WaitAsync(limit.Token);
        await entering.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!entering.IsCompletedSuccessfully)
        {
            // The server does not read, and a frame is incomplete. The transport is aborted next.
            return false;
        }

        await socket.FinishAsync(limit.Token).ConfigureAwait(false);
        await _receiveEnded.Task.WaitAsync(limit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return true;
    }

    /// <summary>One active subscription.</summary>
    /// <param name="results">Receives rows and the end of the subscription.</param>
    private sealed class Watch(ChannelWriter<QueryObservation> results)
    {
        /// <summary>Gets the mailbox of the consumer.</summary>
        internal ChannelWriter<QueryObservation> Results { get; } = results;

        /// <summary>Gets or sets a value indicating whether the first rows have arrived. Only the receiver uses it.</summary>
        internal bool HasSnapshot { get; set; }
    }
}
