// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Keeps an immutable service alive until its final execution reader exits.</summary>
/// <typeparam name="T">The snapshot service type.</typeparam>
internal sealed class AsyncServiceLeaseManager<T> : IAsyncDisposable
    where T : class
{
    /// <summary>Serializes lifetime transitions.</summary>
    private readonly Lock _gate = new();

    /// <summary>The immutable service.</summary>
    private readonly T _service;

    /// <summary>Asynchronous service destruction.</summary>
    private readonly Func<T, ValueTask> _destroy;

    /// <summary>Shared final cleanup completion.</summary>
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Number of outstanding execution readers.</summary>
    private int _readers;

    /// <summary>Whether new acquisitions are prohibited.</summary>
    private bool _retired;

    /// <summary>Initializes a new instance of the <see cref="AsyncServiceLeaseManager{T}"/> class.</summary>
    /// <param name="service">The immutable service.</param>
    /// <param name="destroy">The destruction callback.</param>
    internal AsyncServiceLeaseManager(T service, Func<T, ValueTask> destroy)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(destroy);
        _service = service;
        _destroy = destroy;
    }

    /// <summary>Retires the owner and asynchronously observes final destruction.</summary>
    /// <returns>The shared destruction completion, including cleanup failure.</returns>
    public ValueTask DisposeAsync()
    {
        bool destroy;
        lock (_gate)
        {
            destroy = !_retired && _readers == 0;
            _retired = true;
        }

        if (destroy)
        {
            _ = DestroyAsync();
        }

        return new(_completion.Task);
    }

    /// <summary>Acquires a reader before retirement.</summary>
    /// <returns>A reader owning a reference to the service.</returns>
    internal Lease Acquire()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_retired, this);
            checked
            {
                _readers++;
            }

            return new(this, _service);
        }
    }

    /// <summary>Releases one reader and starts final cleanup when retired.</summary>
    /// <returns>The final cleanup task when this is the last retired reader.</returns>
    private ValueTask Release()
    {
        bool destroy;
        lock (_gate)
        {
            _readers--;
            destroy = _retired && _readers == 0;
        }

        if (destroy)
        {
            _ = DestroyAsync();
            return new(_completion.Task);
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Runs destruction and publishes its outcome.</summary>
    /// <returns>The cleanup publication task.</returns>
    private async Task DestroyAsync()
    {
        try
        {
            await _destroy(_service).ConfigureAwait(false);
            _completion.SetResult();
        }
        catch (Exception exception)
        {
            _completion.SetException(exception);
        }
    }

    /// <summary>A single execution reference; retain it throughout asynchronous enumeration.</summary>
    internal sealed class Lease : IAsyncDisposable
    {
        /// <summary>The service lifetime owner.</summary>
        private readonly AsyncServiceLeaseManager<T> _owner;

        /// <summary>Serializes lifetime transitions.</summary>
        private readonly Lock _gate = new();

        /// <summary>Shared completion for this reference release.</summary>
        private Task? _release;

        /// <summary>Initializes a new instance of the <see cref="Lease"/> class.</summary>
        /// <param name="owner">The service owner.</param>
        /// <param name="service">The protected service.</param>
        internal Lease(AsyncServiceLeaseManager<T> owner, T service)
        {
            _owner = owner;
            Service = service;
        }

        /// <summary>Gets the immutable service protected by this execution reference.</summary>
        internal T Service { get; }

        /// <summary>Releases this reference exactly once.</summary>
        /// <returns>The release completion, including any final cleanup failure.</returns>
        public ValueTask DisposeAsync()
        {
            Task release;
            lock (_gate)
            {
                _release ??= _owner.Release().AsTask();
                release = _release;
            }

            return new(release);
        }
    }
}
