// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.ExceptionServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Serves bounded subscriptions and operations over one reactive V1 link.</summary>
internal static class DatabaseLinkSession
{
    /// <summary>Seconds in which a peer must send its next message and accept a response.</summary>
    private const int PeerTimeoutSeconds = 100;

    /// <summary>Serves an already accepted reactive V1 request.</summary>
    /// <param name="stream">Authenticated duplex transport.</param>
    /// <param name="authorize">Checks named operation and subscription permission.</param>
    /// <param name="execute">Runs a named operation.</param>
    /// <param name="watch">Observes a named query.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>Session completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task ServeAsync(
        Stream stream,
        Func<string, bool, CancellationToken, ValueTask<bool>> authorize,
        Func<string, CancellationToken, Task<byte[]>> execute,
        Func<string, CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> watch,
        CancellationToken cancellationToken) =>
        ServeAsync(stream, authorize, execute, watch, TimeSpan.FromSeconds(PeerTimeoutSeconds), cancellationToken);

    /// <summary>Serves an already accepted reactive V1 request with a bounded peer response time.</summary>
    /// <param name="stream">Authenticated duplex transport.</param>
    /// <param name="authorize">Checks named operation and subscription permission.</param>
    /// <param name="execute">Runs a named operation.</param>
    /// <param name="watch">Observes a named query.</param>
    /// <param name="timeout">Longest silence of the peer and longest write of one response.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>Session completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task ServeAsync(
        Stream stream,
        Func<string, bool, CancellationToken, ValueTask<bool>> authorize,
        Func<string, CancellationToken, Task<byte[]>> execute,
        Func<string, CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> watch,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        new Session(stream, authorize, execute, watch, timeout, cancellationToken).RunAsync();

    /// <summary>Owns the bounded workers and serialized transport writer.</summary>
    [System.Diagnostics.DebuggerDisplay("Subscriptions = {_subscriptions.Count}")]
    private sealed class Session : IDisposable
    {
        /// <summary>Maximum active workers.</summary>
        private const int MaximumSubscriptions = 32;

        /// <summary>Maximum commands waiting for their turn before the reader applies backpressure.</summary>
        private const int MaximumOperations = 32;

        /// <summary>Reactive V1 acknowledgement.</summary>
        private static readonly byte[] Accepted = [0, 1];

        /// <summary>Authenticated duplex transport.</summary>
        private readonly Stream _stream;

        /// <summary>Permission checker.</summary>
        private readonly Func<string, bool, CancellationToken, ValueTask<bool>> _authorize;

        /// <summary>Operation executor.</summary>
        private readonly Func<string, CancellationToken, Task<byte[]>> _execute;

        /// <summary>Observation factory.</summary>
        private readonly Func<string, CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> _watch;

        /// <summary>Longest silence of the peer and longest write of one response.</summary>
        private readonly TimeSpan _timeout;

        /// <summary>Cancellation requested by the host.</summary>
        private readonly CancellationToken _stopping;

        /// <summary>Session cancellation.</summary>
        private readonly CancellationTokenSource _lifetime;

        /// <summary>Whole-frame writer gate.</summary>
        private readonly SemaphoreSlim _writes = new(1, 1);

        /// <summary>Workers, modified only by the reader.</summary>
        private readonly Dictionary<int, Subscription> _subscriptions = [];

        /// <summary>Operations in request order, modified only by the reader. Each waits for its predecessor.</summary>
        private readonly Queue<Task> _operations = new();

        /// <summary>Most recently requested operation.</summary>
        private Task _lastOperation = Task.CompletedTask;

        /// <summary>Initializes a new instance of the <see cref="Session"/> class.</summary>
        /// <param name="stream">Authenticated duplex stream.</param>
        /// <param name="authorize">Current permission checker.</param>
        /// <param name="execute">Named operation executor.</param>
        /// <param name="watch">Named observation factory.</param>
        /// <param name="timeout">Longest silence of the peer and longest write of one response.</param>
        /// <param name="token">Worker cancellation token.</param>
        internal Session(
            Stream stream,
            Func<string, bool, CancellationToken, ValueTask<bool>> authorize,
            Func<string, CancellationToken, Task<byte[]>> execute,
            Func<string, CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> watch,
            TimeSpan timeout,
            CancellationToken token)
        {
            _stream = stream;
            _authorize = authorize;
            _execute = execute;
            _watch = watch;
            _timeout = timeout;
            _stopping = token;
            _lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _stream.Dispose();
            _writes.Dispose();
            _lifetime.Dispose();
        }

        /// <summary>Runs the reader until disconnect, joins all workers and releases the session.</summary>
        /// <returns>Asynchronous operation completion.</returns>
        /// <exception cref="IOException">The peer stopped sending or accepting messages.</exception>
        /// <exception cref="OperationCanceledException">The host stopped the session.</exception>
        internal async Task RunAsync()
        {
            try
            {
                await DatabaseLinkFrame.WriteAsync(_stream, Accepted, _lifetime.Token).ConfigureAwait(false);
                while (true)
                {
                    using var readTimeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                    readTimeout.CancelAfter(_timeout);
                    var message = await DatabaseLinkWire.ReadAsync(_stream, true, readTimeout.Token).ConfigureAwait(false);
                    await PruneCompletedAsync().ConfigureAwait(false);
                    await DispatchAsync(message).ConfigureAwait(false);
                }
            }
            catch (IOException error) when (_stopping.IsCancellationRequested)
            {
                // Windows can report a canceled socket read as an aborted transfer.
                throw new OperationCanceledException("The host stopped the reactive link.", error, _stopping);
            }
            catch (OperationCanceledException error) when (!_stopping.IsCancellationRequested)
            {
                throw new IOException("The reactive link ended because its peer stopped responding.", error);
            }
            finally
            {
                await _lifetime.CancelAsync().ConfigureAwait(false);
                await _lastOperation.ConfigureAwait(false);
                foreach (var subscription in _subscriptions.Values)
                {
                    await subscription.Work.ConfigureAwait(false);
                    subscription.Cancellation.Dispose();
                }

                Dispose();
            }
        }

        /// <summary>Removes workers that have finished without retaining historical tasks.</summary>
        /// <returns>Asynchronous operation completion.</returns>
        private async Task PruneCompletedAsync()
        {
            List<int>? completed = null;
            foreach (var pair in _subscriptions)
            {
                if (!pair.Value.IsEnding)
                {
                    continue;
                }

                // The peer can react to the terminal frame before its worker has returned.
                await pair.Value.Work.ConfigureAwait(false);
                (completed ??= []).Add(pair.Key);
                pair.Value.Cancellation.Dispose();
            }

            if (completed is not null)
            {
                foreach (var id in completed)
                {
                    _ = _subscriptions.Remove(id);
                }
            }
        }

        /// <summary>Dispatches a validated request.</summary>
        /// <param name="message">Validated request message.</param>
        /// <returns>Asynchronous operation completion.</returns>
        /// <exception cref="InvalidDataException">Duplicate active identifier or invalid request kind.</exception>
        private async Task DispatchAsync(DatabaseLinkMessage message)
        {
            if (message.Kind == DatabaseLinkKind.Ping)
            {
                await SendAsync(DatabaseLinkKind.Pong, 0, 0, ReadOnlyMemory<byte>.Empty, _lifetime.Token).ConfigureAwait(false);
                return;
            }

            if (message.Kind == DatabaseLinkKind.Unsubscribe)
            {
                await UnsubscribeAsync(message.Id).ConfigureAwait(false);
                return;
            }

            if (_subscriptions.ContainsKey(message.Id))
            {
                throw new InvalidDataException("Link request identifier is already active.");
            }

            var name = Encoding.ASCII.GetString(message.Payload);

            // The wire reader accepts only four request kinds. Both control cases returned above.
            if (message.Kind == DatabaseLinkKind.Subscribe)
            {
                await SubscribeAsync(message.Id, name).ConfigureAwait(false);
            }
            else
            {
                await EnqueueAsync(message.Id, name).ConfigureAwait(false);
            }
        }

        /// <summary>Queues an operation so that the reader keeps answering heartbeats and removals while it runs.</summary>
        /// <param name="id">Correlation identifier.</param>
        /// <param name="name">Registered operation name.</param>
        /// <returns>Completion when the bounded queue has accepted the operation.</returns>
        private async Task EnqueueAsync(int id, string name)
        {
            while (_operations.TryPeek(out var oldest) && (oldest.IsCompleted || _operations.Count >= MaximumOperations))
            {
                await oldest.ConfigureAwait(false);
                _ = _operations.Dequeue();
            }

            var previous = _lastOperation;

            // An operation can compute for a long time before it returns its thread.
            _lastOperation = Task.Run(() => ExecuteAsync(previous, id, name), CancellationToken.None);
            _operations.Enqueue(_lastOperation);
        }

        /// <summary>Cancels and joins a worker before acknowledging removal.</summary>
        /// <param name="id">Correlation identifier.</param>
        /// <returns>Asynchronous operation completion.</returns>
        private async Task UnsubscribeAsync(int id)
        {
            if (_subscriptions.Remove(id, out var subscription))
            {
                await subscription.Cancellation.CancelAsync().ConfigureAwait(false);
                await subscription.Work.ConfigureAwait(false);
                subscription.Cancellation.Dispose();
            }

            await SendAsync(DatabaseLinkKind.Completed, id, 0, ReadOnlyMemory<byte>.Empty, _lifetime.Token).ConfigureAwait(false);
        }

        /// <summary>Starts one bounded observation worker.</summary>
        /// <param name="id">Correlation identifier.</param>
        /// <param name="name">Registered operation name.</param>
        /// <returns>Asynchronous operation completion.</returns>
        private async Task SubscribeAsync(int id, string name)
        {
            if (_subscriptions.Count >= MaximumSubscriptions)
            {
                await SendAsync(DatabaseLinkKind.Error, id, 0, ReadOnlyMemory<byte>.Empty, _lifetime.Token).ConfigureAwait(false);
                return;
            }

            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            var worker = new Subscription(cancellation);
            _subscriptions.Add(id, worker);
            worker.Work = Task.Run(() => ObserveAsync(worker, id, name), CancellationToken.None);
        }

        /// <summary>Authorizes and executes one operation after its predecessor, isolating operation failures.</summary>
        /// <param name="previous">Earlier operation, which never fails.</param>
        /// <param name="id">Correlation identifier.</param>
        /// <param name="name">Registered operation name.</param>
        /// <returns>Asynchronous operation completion.</returns>
        private async Task ExecuteAsync(Task previous, int id, string name)
        {
            await previous.ConfigureAwait(false);
            try
            {
                _lifetime.Token.ThrowIfCancellationRequested();
                if (!await _authorize(name, false, _lifetime.Token).ConfigureAwait(false))
                {
                    await SendAsync(DatabaseLinkKind.Denied, id, 0, ReadOnlyMemory<byte>.Empty, _lifetime.Token).ConfigureAwait(false);
                    return;
                }

                var rows = await _execute(name, _lifetime.Token).ConfigureAwait(false);
                await SendAsync(DatabaseLinkKind.Result, id, 0, rows, _lifetime.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                await ReportAsync(DatabaseLinkKind.Error, id).ConfigureAwait(false);
            }
        }

        /// <summary>Writes an entire frame, allowing only session cancellation after writing begins.</summary>
        /// <param name="kind">Response message kind.</param>
        /// <param name="id">Correlation identifier.</param>
        /// <param name="version">Snapshot version.</param>
        /// <param name="payload">Bounded response payload.</param>
        /// <param name="token">Worker cancellation token.</param>
        /// <returns>Asynchronous operation completion.</returns>
        /// <exception cref="InvalidDataException">Response exceeds the payload limit.</exception>
        private async Task SendAsync(DatabaseLinkKind kind, int id, long version, ReadOnlyMemory<byte> payload, CancellationToken token)
        {
            if (payload.Length > DatabaseLinkWire.MaximumPayloadLength)
            {
                throw new InvalidDataException("Link response exceeds the payload limit.");
            }

            await _writes.WaitAsync(token).ConfigureAwait(false);
            Exception? failure = null;
            try
            {
                // A peer that sends but never reads must not keep the session and its workers.
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
                deadline.CancelAfter(_timeout);
                await DatabaseLinkWire.WriteAsync(_stream, kind, id, version, payload, deadline.Token).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                // The peer may have received a part of the frame, so no other frame can follow.
                await _lifetime.CancelAsync().ConfigureAwait(false);
                failure = error;
            }
            finally
            {
                _ = _writes.Release();
            }

            if (failure is not null)
            {
                ExceptionDispatchInfo.Throw(failure);
            }
        }

        /// <summary>Runs one observation and contains errors within its correlation identifier.</summary>
        /// <param name="subscription">Worker owned by the reader.</param>
        /// <param name="id">Correlation identifier.</param>
        /// <param name="name">Registered operation name.</param>
        /// <returns>Asynchronous operation completion.</returns>
        private async Task ObserveAsync(Subscription subscription, int id, string name)
        {
            var token = subscription.Cancellation.Token;
            DatabaseLinkKind terminal;
            try
            {
                terminal = await EmitUpdatesAsync(id, name, token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The peer learns only that its observation failed.
                terminal = DatabaseLinkKind.Error;
            }

            subscription.IsEnding = true;
            if (!token.IsCancellationRequested)
            {
                await ReportAsync(terminal, id).ConfigureAwait(false);
            }
        }

        /// <summary>Sends the last frame of an identifier while respecting connection teardown.</summary>
        /// <param name="kind">Terminal message kind.</param>
        /// <param name="id">Correlation identifier.</param>
        /// <returns>Completion, which never fails.</returns>
        private async Task ReportAsync(DatabaseLinkKind kind, int id)
        {
            try
            {
                await SendAsync(kind, id, 0, ReadOnlyMemory<byte>.Empty, _lifetime.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // A peer that cannot receive its answer has no use for the session.
                await _lifetime.CancelAsync().ConfigureAwait(false);
            }
        }

        /// <summary>Checks permissions before observation and each emission.</summary>
        /// <param name="id">Correlation identifier.</param>
        /// <param name="name">Registered operation name.</param>
        /// <param name="token">Worker cancellation token.</param>
        /// <returns>The terminal message kind.</returns>
        private async Task<DatabaseLinkKind> EmitUpdatesAsync(int id, string name, CancellationToken token)
        {
            if (!await _authorize(name, true, token).ConfigureAwait(false))
            {
                return DatabaseLinkKind.Denied;
            }

            var kind = DatabaseLinkKind.Snapshot;
            var updates = _watch(name, token).GetAsyncEnumerator(token);
            try
            {
                while (await updates.MoveNextAsync().ConfigureAwait(false))
                {
                    if (!await _authorize(name, true, token).ConfigureAwait(false))
                    {
                        return DatabaseLinkKind.Denied;
                    }

                    var update = updates.Current;
                    await SendAsync(kind, id, update.Version, update.Rows, token).ConfigureAwait(false);
                    kind = DatabaseLinkKind.Update;
                }
            }
            finally
            {
                await updates.DisposeAsync().ConfigureAwait(false);
            }

            return DatabaseLinkKind.Completed;
        }
    }

    /// <summary>Owns one bounded worker and its cancellation source.</summary>
    /// <param name="cancellation">Worker cancellation.</param>
    private sealed class Subscription(CancellationTokenSource cancellation)
    {
        /// <summary>Gets worker cancellation.</summary>
        internal CancellationTokenSource Cancellation { get; } = cancellation;

        /// <summary>Gets or sets worker completion. Workers never fail.</summary>
        internal Task Work { get; set; } = Task.CompletedTask;

        /// <summary>Gets or sets a value indicating whether only the terminal frame remains to be sent.</summary>
        internal bool IsEnding
        {
            get => Volatile.Read(ref field);
            set => Volatile.Write(ref field, value);
        }
    }
}
