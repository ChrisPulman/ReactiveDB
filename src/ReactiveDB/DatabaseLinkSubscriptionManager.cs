// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace ReactiveDB;

/// <summary>Shares a named query and retains only the latest pending update for each watcher.</summary>
[System.Diagnostics.DebuggerDisplay("Shared queries = {_subscriptions.Count}")]
public sealed class DatabaseLinkSubscriptionManager
{
    /// <summary>Serializes only subscriber bookkeeping and nonblocking channel writes.</summary>
    private readonly Lock _gate = new();

    /// <summary>Active shared sources by authorized operation name.</summary>
    private readonly Dictionary<string, Subscription> _subscriptions =
#if NET11_0_OR_GREATER
        [with(StringComparer.Ordinal)];
#else
        new(StringComparer.Ordinal);
#endif

    /// <summary>Watches an authorized operation, sharing its evaluation with existing watchers.</summary>
    /// <param name="name">Authorized operation name.</param>
    /// <param name="source">Creates the shared source for the operation.</param>
    /// <param name="cancellationToken">Cancels this watcher.</param>
    /// <returns>Initial current snapshot followed by latest pending updates.</returns>
    public IAsyncEnumerable<DatabaseLinkUpdate> WatchAsync(
        string name,
        Func<CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> source,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(source);
        return ObserveAsync(name, source, cancellationToken);
    }

    /// <summary>Attaches one reader to the shared producer for the lifetime of its enumerator.</summary>
    /// <param name="name">Operation and authorization scope.</param>
    /// <param name="source">Shared source factory.</param>
    /// <param name="cancellationToken">Watch cancellation.</param>
    /// <returns>Coalesced observations.</returns>
    private async IAsyncEnumerable<DatabaseLinkUpdate> ObserveAsync(
        string name,
        Func<CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> source,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var channel = Channel.CreateBounded<DatabaseLinkUpdate>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            AllowSynchronousContinuations = false,
        });
        Subscription subscription;
        DatabaseLinkUpdate? initial;
        bool start;
        lock (_gate)
        {
            start = !_subscriptions.TryGetValue(name, out subscription!);
            if (start)
            {
                subscription = new();
                _subscriptions.Add(name, subscription);
            }

            initial = subscription.Current;
            _ = subscription.Watchers.Add(channel);
        }

        if (start)
        {
            _ = Task.Run(() => RunAsync(name, subscription, source), CancellationToken.None);
        }

        try
        {
            // Keep the joining snapshot separate from the replaceable pending slot.
            if (initial is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return initial;
            }

            await foreach (var update in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return update;
            }
        }
        finally
        {
            lock (_gate)
            {
                _ = subscription.Watchers.Remove(channel);
                if (subscription.Watchers.Count == 0 && !subscription.Terminated)
                {
                    subscription.Terminated = true;
                    _ = _subscriptions.Remove(name);

                    // Cancellation callbacks run asynchronously, never beneath the bookkeeping lock.
                    subscription.Cancellation = subscription.Stop.CancelAsync();
                }
            }
        }
    }

    /// <summary>Replaces the current snapshot and offers it to every watcher.</summary>
    /// <param name="subscription">Shared producer state.</param>
    /// <param name="update">New snapshot.</param>
    /// <returns>Whether the source still has watchers.</returns>
    private bool Publish(Subscription subscription, DatabaseLinkUpdate update)
    {
        lock (_gate)
        {
            if (subscription.Terminated)
            {
                return false;
            }

            subscription.Current = update;
            foreach (var watcher in subscription.Watchers)
            {
                _ = watcher.Writer.TryWrite(update);
            }

            return true;
        }
    }

    /// <summary>Evaluates the source once and fans out without awaiting consumers.</summary>
    /// <param name="name">Operation whose active entry is owned by this producer.</param>
    /// <param name="subscription">Shared producer state.</param>
    /// <param name="source">Creates the asynchronous query stream.</param>
    /// <returns>Producer cleanup completion.</returns>
    private async Task RunAsync(string name, Subscription subscription, Func<CancellationToken, IAsyncEnumerable<DatabaseLinkUpdate>> source)
    {
        Exception? failure = null;
        try
        {
            subscription.Stop.Token.ThrowIfCancellationRequested();
            var updates = source(subscription.Stop.Token).GetAsyncEnumerator(subscription.Stop.Token);
            try
            {
                while (await updates.MoveNextAsync().ConfigureAwait(false) && Publish(subscription, updates.Current))
                {
                    // Publishing stops the source after the last watcher has left.
                }
            }
            finally
            {
                await updates.DisposeAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (subscription.Stop.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            failure = exception;
        }
        finally
        {
            Task cancellation;
            lock (_gate)
            {
                if (!subscription.Terminated)
                {
                    subscription.Terminated = true;
                    _ = _subscriptions.Remove(name);
                }

                foreach (var watcher in subscription.Watchers)
                {
                    _ = watcher.Writer.TryComplete(failure);
                }

                subscription.Watchers.Clear();
                subscription.Current = null;
                cancellation = subscription.Cancellation;
            }

            try
            {
                await cancellation.ConfigureAwait(false);
            }
            finally
            {
                subscription.Dispose();
            }
        }
    }

    /// <summary>Owns one producer cancellation lifetime and its active watchers.</summary>
    private sealed class Subscription : IDisposable
    {
        /// <summary>Gets cancellation for the shared source.</summary>
        internal CancellationTokenSource Stop { get; } = new();

        /// <summary>Gets the channels receiving nonblocking latest-value updates.</summary>
        internal HashSet<Channel<DatabaseLinkUpdate>> Watchers { get; } = [];

        /// <summary>Gets or sets the current snapshot for an atomic joining replay.</summary>
        internal DatabaseLinkUpdate? Current { get; set; }

        /// <summary>Gets or sets a value indicating whether the entry has been evicted.</summary>
        internal bool Terminated { get; set; }

        /// <summary>Gets or sets completion of asynchronously invoked cancellation callbacks.</summary>
        internal Task Cancellation { get; set; } = Task.CompletedTask;

        /// <summary>Releases cancellation resources after producer and callback completion.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Stop.Dispose();
    }
}
