// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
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
        ServeAsync(stream, authorize, execute, watch, timeout, TimeProvider.System, cancellationToken);

    /// <summary>Serves an already accepted reactive V1 request with a given clock for repeated permission checks.</summary>
    /// <param name="stream">Authenticated duplex transport.</param>
    /// <param name="authorize">Checks named operation and subscription permission.</param>
    /// <param name="execute">Runs a named operation.</param>
    /// <param name="watch">Observes a named query.</param>
    /// <param name="timeout">Longest silence of the peer and longest write of one response.</param>
    /// <param name="time">Measures how long a repeated permission check keeps the writer.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>Session completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task ServeAsync(
        Stream stream,
        Func<string, bool, CancellationToken, ValueTask<bool>> authorize,
        Func<string, CancellationToken, Task<byte[]>> execute,
        Func<string, CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> watch,
        TimeSpan timeout,
        TimeProvider time,
        CancellationToken cancellationToken) =>
        new Session(stream, authorize, execute, watch, timeout, time, cancellationToken).RunAsync();

    /// <summary>Owns the bounded workers and serialized transport writer.</summary>
    [System.Diagnostics.DebuggerDisplay("Subscriptions = {_subscriptions.Count}")]
    private sealed class Session : IAsyncDisposable
    {
        /// <summary>Maximum active workers.</summary>
        private const int MaximumSubscriptions = 32;

        /// <summary>
        /// Maximum commands without an answer, including the running one. Released clients send any number and expect them to wait.
        /// A waiting command keeps only its name, so the memory stays bounded. The reader refuses more and never waits for a command.
        /// </summary>
        private const int MaximumOperations = 1024;

        /// <summary>Time in which the first repeated permission check may keep other frames waiting. Each further one gets twice as much.</summary>
        private const int PermissionHoldMilliseconds = 100;

        /// <summary>Longest time in which a repeated permission check may keep other frames waiting.</summary>
        private const int MaximumPermissionHoldMilliseconds = 3200;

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

        /// <summary>Measures how long a repeated permission check keeps the writer.</summary>
        private readonly TimeProvider _time;

        /// <summary>Cancellation requested by the host.</summary>
        private readonly CancellationToken _stopping;

        /// <summary>Session cancellation.</summary>
        private readonly CancellationTokenSource _lifetime;

        /// <summary>Whole-frame writer gate.</summary>
        private readonly SemaphoreSlim _writes = new(1, 1);

        /// <summary>Workers, modified only by the reader.</summary>
        private readonly Dictionary<int, Subscription> _subscriptions = [];

        /// <summary>
        /// Identifiers of operations, with a value that tells whether the answer is being written.
        /// The reader adds them. The owner of the writer gate sets the value and removes the identifier behind the answer.
        /// </summary>
        private readonly ConcurrentDictionary<int, bool> _operations = new();

        /// <summary>Frames written so far. Only the owner of the writer gate changes it.</summary>
        private long _writtenFrames;

        /// <summary>Most recently requested operation, which waits for its predecessor.</summary>
        private Task _lastOperation = Task.CompletedTask;

        /// <summary>Initializes a new instance of the <see cref="Session"/> class.</summary>
        /// <param name="stream">Authenticated duplex stream.</param>
        /// <param name="authorize">Current permission checker.</param>
        /// <param name="execute">Named operation executor.</param>
        /// <param name="watch">Named observation factory.</param>
        /// <param name="timeout">Longest silence of the peer and longest write of one response.</param>
        /// <param name="time">Clock for repeated permission checks.</param>
        /// <param name="token">Worker cancellation token.</param>
        internal Session(
            Stream stream,
            Func<string, bool, CancellationToken, ValueTask<bool>> authorize,
            Func<string, CancellationToken, Task<byte[]>> execute,
            Func<string, CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> watch,
            TimeSpan timeout,
            TimeProvider time,
            CancellationToken token)
        {
            _stream = stream;
            _authorize = authorize;
            _execute = execute;
            _watch = watch;
            _timeout = timeout;
            _time = time;
            _stopping = token;
            _lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            // A WebSocket answers the close message of its peer here.
            await _stream.DisposeAsync().ConfigureAwait(false);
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

                await DisposeAsync().ConfigureAwait(false);
            }
        }

        /// <summary>Rejects a response above the limit before it waits for the writer.</summary>
        /// <param name="payload">Response payload.</param>
        /// <exception cref="InvalidDataException">Response exceeds the payload limit.</exception>
        private static void CheckLength(ReadOnlyMemory<byte> payload)
        {
            if (payload.Length > DatabaseLinkWire.MaximumPayloadLength)
            {
                throw new InvalidDataException("Link response exceeds the payload limit.");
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
        /// <exception cref="InvalidDataException">The identifier belongs to an active request.</exception>
        private async Task DispatchAsync(DatabaseLinkMessage message)
        {
            if (message.Kind == DatabaseLinkKind.Ping)
            {
                await SendAsync(DatabaseLinkKind.Pong, 0, 0, ReadOnlyMemory<byte>.Empty, _lifetime.Token).ConfigureAwait(false);
                return;
            }

            if (_operations.TryGetValue(message.Id, out var isResponding))
            {
                if (!isResponding)
                {
                    // An operation cannot be removed, and its identifier cannot be used again before its answer.
                    throw new InvalidDataException("Link request identifier belongs to an active operation.");
                }

                // The peer can already have the answer while its write has not returned. The request continues behind that write.
                await _writes.WaitAsync(_lifetime.Token).ConfigureAwait(false);
                _ = _writes.Release();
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

        /// <summary>Queues an operation, or refuses it without running it when the queue is full. The reader never waits for an operation.</summary>
        /// <param name="id">Correlation identifier.</param>
        /// <param name="name">Registered operation name.</param>
        /// <returns>Completion when the operation is queued or refused.</returns>
        private async Task EnqueueAsync(int id, string name)
        {
            if (_operations.Count >= MaximumOperations)
            {
                await _writes.WaitAsync(_lifetime.Token).ConfigureAwait(false);

                // An answer that was being written before counted as well, although the peer could already have it.
                if (_operations.Count >= MaximumOperations)
                {
                    await WriteEnteredAsync(DatabaseLinkKind.Error, id, 0, ReadOnlyMemory<byte>.Empty).ConfigureAwait(false);
                    return;
                }

                _ = _writes.Release();
            }

            _ = _operations.TryAdd(id, false);
            var previous = _lastOperation;

            // An operation can compute for a long time before it returns its thread.
            _lastOperation = Task.Run(() => ExecuteAsync(previous, id, name), CancellationToken.None);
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
            if (_lifetime.IsCancellationRequested)
            {
                return;
            }

            try
            {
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
            CheckLength(payload);
            await _writes.WaitAsync(token).ConfigureAwait(false);
            await WriteEnteredAsync(kind, id, version, payload).ConfigureAwait(false);
        }

        /// <summary>Writes an observation only while its permission is current.</summary>
        /// <param name="kind">Snapshot or update.</param>
        /// <param name="id">Correlation identifier.</param>
        /// <param name="name">Registered operation name.</param>
        /// <param name="update">Observed rows.</param>
        /// <param name="token">Worker cancellation token.</param>
        /// <returns>False when the permission was withdrawn, and the frame was not sent.</returns>
        /// <exception cref="InvalidDataException">Response exceeds the payload limit.</exception>
        private async Task<bool> SendObservationAsync(DatabaseLinkKind kind, int id, string name, DatabaseLinkUpdate update, CancellationToken token)
        {
            var asked = Volatile.Read(ref _writtenFrames);
            var hold = PermissionHoldMilliseconds;
            var permission = CheckObservationAsync(name, token);
            while (await permission.ConfigureAwait(false))
            {
                CheckLength(update.Rows);
                var isFree = await _writes.WaitAsync(TimeSpan.Zero, token).ConfigureAwait(false);
                if (!isFree)
                {
                    await _writes.WaitAsync(token).ConfigureAwait(false);
                }

                if (!isFree || asked != _writtenFrames)
                {
                    // The permission can be withdrawn while other frames are written, so only a check that started after them counts.
                    asked = _writtenFrames;
                    permission = RepeatCheckAsync(name, token);
                    await ((Task)permission).WaitAsync(TimeSpan.FromMilliseconds(hold), _time, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    if (!permission.IsCompletedSuccessfully || !await permission.ConfigureAwait(false))
                    {
                        // A slow check continues without the writer. The loop reports a refusal or a failure.
                        _ = _writes.Release();

                        // Frames that pass meanwhile make this answer worthless. The next check keeps the writer longer, so the rows are not held back forever.
                        hold = Math.Min(hold + hold, MaximumPermissionHoldMilliseconds);
                        continue;
                    }
                }

                await WriteEnteredAsync(kind, id, update.Version, update.Rows).ConfigureAwait(false);
                return true;
            }

            return false;
        }

        /// <summary>Asks the host again on another thread. A host callback can compute before it returns its task, and must not keep the writer.</summary>
        /// <param name="name">Registered operation name.</param>
        /// <param name="token">Worker cancellation token.</param>
        /// <returns>Whether the peer may observe the operation now.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private Task<bool> RepeatCheckAsync(string name, CancellationToken token) =>
            Task.Run(() => CheckObservationAsync(name, token), CancellationToken.None);

        /// <summary>Asks the host for the permission to observe, and turns an immediate failure into a failed task.</summary>
        /// <param name="name">Registered operation name.</param>
        /// <param name="token">Worker cancellation token.</param>
        /// <returns>Whether the peer may observe the operation now.</returns>
        private async Task<bool> CheckObservationAsync(string name, CancellationToken token) =>
            await _authorize(name, true, token).ConfigureAwait(false);

        /// <summary>Writes a frame while the caller owns the writer gate, and releases the gate.</summary>
        /// <param name="kind">Response message kind.</param>
        /// <param name="id">Correlation identifier.</param>
        /// <param name="version">Snapshot version.</param>
        /// <param name="payload">Bounded response payload.</param>
        /// <returns>Asynchronous operation completion.</returns>
        private async Task WriteEnteredAsync(DatabaseLinkKind kind, int id, long version, ReadOnlyMemory<byte> payload)
        {
            Exception? failure = null;
            try
            {
                // The peer can use the identifier of an operation again as soon as it has the answer, which can be before the write returns.
                _ = _operations.TryUpdate(id, true, false);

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
                _ = _operations.TryRemove(id, out _);
                _writtenFrames++;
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

        /// <summary>Checks permissions before observation and directly before each emission.</summary>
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
                    if (!await SendObservationAsync(kind, id, name, updates.Current, token).ConfigureAwait(false))
                    {
                        return DatabaseLinkKind.Denied;
                    }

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
