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

    /// <summary>Stops connection background workers.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>Latest result mailboxes indexed by subscription.</summary>
    private readonly ConcurrentDictionary<int, Channel<QueryObservation>> _subscriptions = new();

    /// <summary>Pending one-shot responses.</summary>
    private readonly ConcurrentDictionary<int, TaskCompletionSource<byte[]>> _requests = new();

    /// <summary>Token retained safely after source disposal.</summary>
    private readonly CancellationToken _lifetimeToken;

    /// <summary>Indicates successful protocol negotiation.</summary>
    private bool _reactive;

    /// <summary>Monotonic connection correlation counter.</summary>
    private int _nextId;

    /// <summary>First receive failure, recorded before pending senders are canceled.</summary>
    private volatile Exception? _failure;

    /// <summary>Protects repeated disposal.</summary>
    private int _disposed;

    /// <summary>Owned receive worker.</summary>
    private Task _completion = Task.CompletedTask;

    /// <summary>Owned heartbeat worker.</summary>
    private Task _heartbeat = Task.CompletedTask;

    /// <summary>Gets transport completion for connection supervision.</summary>
    internal Task Completion => _completion;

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
    public async IAsyncEnumerable<QueryObservation> WatchQueryAsync(string operation, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        DatabaseLinkFrame.ValidateName(operation);
        if (!_reactive)
        {
            throw new NotSupportedException("Connect using ConnectReactiveAsync to watch queries.");
        }

        var id = NextId();
        var channel = Channel.CreateBounded<QueryObservation>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = true,
            AllowSynchronousContinuations = false,
        });
        _subscriptions[id] = channel;
        var entered = false;
        try
        {
            await EnterAsync(cancellationToken).ConfigureAwait(false);
            entered = true;
            await SendEnteredAsync(DatabaseLinkKind.Subscribe, id, Encoding.ASCII.GetBytes(operation), cancellationToken).ConfigureAwait(false);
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
    /// <returns>The negotiated client.</returns>
    /// <exception cref="NotSupportedException">The server declined the capability.</exception>
    internal static async Task<DatabaseLinkClient> OpenReactiveAsync(Stream stream, TimeSpan interval, TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            await DatabaseLinkFrame.WriteAsync(stream, DatabaseLinkFrame.Request("reactivedb.subscribe"), cancellationToken).ConfigureAwait(false);
            var response = await DatabaseLinkFrame.ReadAsync(stream, DatabaseLinkFrame.MaximumLength, cancellationToken).ConfigureAwait(false);
            if (response.Length != 2 || response[0] != 0 || response[1] != ReactiveVersion)
            {
                throw new NotSupportedException("The server does not support reactive database links.");
            }

            var client = new DatabaseLinkClient(stream) { _reactive = true };
            client._completion = client.ReceiveAsync(timeout);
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
    /// <returns>The operation error, or null for completion.</returns>
    private static Exception? MessageError(DatabaseLinkKind kind) => kind switch
    {
        DatabaseLinkKind.Completed => null,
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

    /// <summary>Allocates a unique positive connection correlation.</summary>
    /// <returns>The next positive identifier.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int NextId() => PositiveId(Interlocked.Increment(ref _nextId));

    /// <summary>Routes one named operation through the shared receiver.</summary>
    /// <param name="operation">Registered operation name.</param>
    /// <param name="cancellationToken">Request cancellation.</param>
    /// <returns>The response payload.</returns>
    private async Task<byte[]> ExecuteReactiveAsync(string operation, CancellationToken cancellationToken)
    {
        DatabaseLinkFrame.ValidateName(operation);
        var id = NextId();
        var result = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _requests[id] = result;
        try
        {
            await EnterAsync(cancellationToken).ConfigureAwait(false);
            await SendEnteredAsync(DatabaseLinkKind.Execute, id, Encoding.ASCII.GetBytes(operation), cancellationToken).ConfigureAwait(false);
            return await result.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _requests.TryRemove(id, out _);
        }
    }

    /// <summary>Waits for the writer gate, which <see cref="WriteAsync"/> releases.</summary>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Completion when the caller owns the writer.</returns>
    private async Task EnterAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken);
        try
        {
            await _gate.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            throw Closed(error);
        }
    }

    /// <summary>Writes a frame. A canceled caller stops waiting, but the shared connection keeps a complete frame.</summary>
    /// <param name="kind">Outgoing message code.</param>
    /// <param name="id">Correlation identifier.</param>
    /// <param name="payload">Message body.</param>
    /// <param name="cancellationToken">Stops waiting for the write.</param>
    /// <returns>Write completion.</returns>
    private async Task SendEnteredAsync(DatabaseLinkKind kind, int id, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        if (await WriteAsync(kind, id, payload).WaitAsync(cancellationToken).ConfigureAwait(false) is { } error)
        {
            throw Closed(error);
        }
    }

    /// <summary>Writes with the lifetime of the connection and releases the writer gate.</summary>
    /// <param name="kind">Outgoing message code.</param>
    /// <param name="id">Correlation identifier.</param>
    /// <param name="payload">Message body.</param>
    /// <returns>The failure, or null. It is a result because its caller may have stopped waiting.</returns>
    private async Task<Exception?> WriteAsync(DatabaseLinkKind kind, int id, ReadOnlyMemory<byte> payload)
    {
        try
        {
            await DatabaseLinkWire.WriteAsync(_stream, kind, id, 0, payload, _lifetimeToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception error)
        {
            await _stream.DisposeAsync().ConfigureAwait(false);
            return error;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>Explains why the connection cannot be used, without reporting a cancellation that the caller never requested.</summary>
    /// <param name="error">Failure of the current operation.</param>
    /// <returns>The error for the caller.</returns>
    private Exception Closed(Exception error)
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return new ObjectDisposedException(nameof(DatabaseLinkClient));
        }

        return _failure is null or IOException
            ? new IOException("The database link connection was lost.", _failure ?? error)
            : new InvalidDataException("The database link received an invalid message.", _failure);
    }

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
        catch (Exception) when (_lifetimeToken.IsCancellationRequested)
        {
            // Only disposal cancels the lifetime while the receiver runs.
        }
        catch (Exception exception)
        {
            _failure = ReceiveFailure(exception);
        }

        var failure = _failure;
        await _lifetime.CancelAsync().ConfigureAwait(false);
        foreach (var subscription in _subscriptions)
        {
            _ = subscription.Value.Writer.TryComplete(failure);
        }

        foreach (var request in _requests)
        {
            _ = request.Value.TrySetException(failure ?? new ObjectDisposedException(nameof(DatabaseLinkClient)));

            // A caller whose request was never written has already received its own error.
            _ = request.Value.Task.Exception;
        }

        await _stream.DisposeAsync().ConfigureAwait(false);
        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }
    }

    /// <summary>Dispatches one validated response to its consumer.</summary>
    /// <param name="message">Validated server response.</param>
    private void Dispatch(DatabaseLinkMessage message)
    {
        if (message.Kind == DatabaseLinkKind.Result && _requests.TryRemove(message.Id, out var request))
        {
            _ = request.TrySetResult(message.Payload);
        }
        else if (message.Kind is DatabaseLinkKind.Snapshot or DatabaseLinkKind.Update && _subscriptions.TryGetValue(message.Id, out var subscription))
        {
            _ = subscription.Writer.TryWrite(DecodeObservation(message.Version, message.Payload));
        }
        else if (message.Kind is DatabaseLinkKind.Denied or DatabaseLinkKind.Error or DatabaseLinkKind.Completed)
        {
            CompleteOperation(message);
        }
    }

    /// <summary>Completes a routed operation or subscription.</summary>
    /// <param name="message">Terminal response.</param>
    private void CompleteOperation(DatabaseLinkMessage message)
    {
        var error = MessageError(message.Kind);
        if (_subscriptions.TryRemove(message.Id, out var ended))
        {
            _ = ended.Writer.TryComplete(error);
        }

        if (_requests.TryRemove(message.Id, out var rejected))
        {
            _ = rejected.TrySetException(error ?? new EndOfStreamException("Link operation completed without a result."));
        }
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
            return;
        }

        await _lifetime.CancelAsync().ConfigureAwait(false);
        await _stream.DisposeAsync().ConfigureAwait(false);
        try
        {
            await Task.WhenAll(_completion, _heartbeat).ConfigureAwait(false);
        }
        catch (Exception) when (_completion.IsFaulted)
        {
            // Completion remains faulted for connection supervision.
        }

        if (_reactive)
        {
            // An abandoned write still releases the gate. Every waiter was canceled above.
            await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        _gate.Dispose();
        _lifetime.Dispose();
    }
}
