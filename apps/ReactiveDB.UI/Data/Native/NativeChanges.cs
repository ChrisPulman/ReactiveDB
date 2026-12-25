// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Publishes the commits to a database and to everything attached to it, whoever made them.</summary>
internal sealed class NativeChanges : IAsyncDisposable
{
    /// <summary>Databases attached to the session.</summary>
    private readonly NativeAttachments _attachments;

    /// <summary>Protects the watchers and keeps notifications in order.</summary>
    private readonly Lock _gate = new();

    /// <summary>Watchers of attached databases with the signals that stop them.</summary>
    private readonly Dictionary<NativeAttachment, CancellationTokenSource> _attached = [];

    /// <summary>Every watcher that was started.</summary>
    private readonly List<Task> _watching = [];

    /// <summary>Stops all watchers.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Receives committed versions.</summary>
    private readonly Signal<long> _signal = new();

    /// <summary>Whether the watchers were stopped, because a source can be closed twice.</summary>
    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="NativeChanges"/> class.</summary>
    /// <param name="store">Database of the session.</param>
    /// <param name="attachments">Databases attached to the session.</param>
    internal NativeChanges(NativeStore store, NativeAttachments attachments)
    {
        _attachments = attachments;
        attachments.Changed += OnAttachmentsChanged;
        var (token, version) = (_closing.Token, store.Current.Version);
        _watching.Add(Task.Run(() => WatchAsync(store, version, token)));
    }

    /// <summary>Gets the committed versions.</summary>
    internal IObservable<long> Versions => _signal;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isClosed, true))
        {
            return;
        }

        _attachments.Changed -= OnAttachmentsChanged;
        await _closing.CancelAsync().ConfigureAwait(false);
        Task[] watching;
        lock (_gate)
        {
            watching = [.. _watching];
        }

        await Task.WhenAll(watching).ConfigureAwait(false);
        foreach (var stop in _attached.Values)
        {
            stop.Dispose();
        }

        _signal.OnCompleted();
        _signal.Dispose();
        _closing.Dispose();
    }

    /// <summary>Publishes the commits of one database until it closes.</summary>
    /// <param name="store">Database to watch.</param>
    /// <param name="known">Version that is not reported, because nothing changed yet, or null.</param>
    /// <param name="cancellationToken">Stops watching.</param>
    /// <returns>The watcher.</returns>
    private async Task WatchAsync(NativeStore store, long? known, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var snapshot in store.WatchAsync(cancellationToken).ConfigureAwait(false))
            {
                if (snapshot.Version == known)
                {
                    continue;
                }

                lock (_gate)
                {
                    _signal.OnNext(snapshot.Version);
                }
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
        {
            // The database was detached or the session is closing. Either can happen before a watcher on a busy computer starts.
        }
    }

    /// <summary>Starts and stops watchers after the attachments changed.</summary>
    /// <param name="sender">Changed list.</param>
    /// <param name="change">Not used.</param>
    private void OnAttachmentsChanged(object? sender, EventArgs change)
    {
        var items = _attachments.Items;
        lock (_gate)
        {
            foreach (var (attachment, stop) in _attached)
            {
                if (ReferenceEquals(items.GetValueOrDefault(attachment.Alias), attachment))
                {
                    continue;
                }

                _ = _attached.Remove(attachment);
                stop.Cancel();
                stop.Dispose();
            }

            foreach (var attachment in items.Values)
            {
                if (_attached.ContainsKey(attachment))
                {
                    continue;
                }

                var stop = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
                _attached.Add(attachment, stop);
                var token = stop.Token;
                _watching.Add(Task.Run(() => WatchAsync(attachment.Store, null, token)));
            }
        }
    }
}
