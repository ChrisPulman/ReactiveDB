// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounds concurrent SQL sessions and serves waiting borrowers in arrival order.</summary>
[System.Diagnostics.DebuggerDisplay("Borrowed = {_borrowed}, Maximum = {_maximumSize}, Disposed = {_disposed}")]
public sealed class DatabaseConnectionPool : IAsyncDisposable
{
    /// <summary>Serializes admission, cancellation cleanup and handoff.</summary>
    private readonly Lock _gate = new();

    /// <summary>Creates a physical session using the immutable pool identity.</summary>
    private readonly Func<PooledSession> _create;

    /// <summary>Maximum outstanding physical sessions.</summary>
    private readonly int _maximumSize;

    /// <summary>Reset physical sessions awaiting reuse.</summary>
    private readonly Queue<PooledSession> _idle = new();

    /// <summary>Borrowers ordered by admission time.</summary>
    private readonly LinkedList<TaskCompletionSource<PooledSession>> _waiters = new();

    /// <summary>Number of sessions owned by leases or assigned waiters.</summary>
    private int _borrowed;

    /// <summary>Whether admission has permanently stopped.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnectionPool"/> class with the local owner identity.</summary>
    /// <param name="database">The application-owned database.</param>
    /// <param name="maximumSize">Maximum concurrent session count.</param>
    public DatabaseConnectionPool(Database database, int maximumSize)
        : this(database, maximumSize, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnectionPool"/> class with the local owner identity.</summary>
    /// <param name="file">The application-owned durable database.</param>
    /// <param name="maximumSize">Maximum concurrent session count.</param>
    public DatabaseConnectionPool(DatabaseFile file, int maximumSize)
        : this(file, maximumSize, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnectionPool"/> class.</summary>
    /// <param name="database">The application-owned database.</param>
    /// <param name="maximumSize">Maximum concurrent session count.</param>
    /// <param name="principal">Optional immutable pool identity.</param>
    public DatabaseConnectionPool(Database database, int maximumSize, string? principal)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSize);
        _maximumSize = maximumSize;
        _create = () => new(database, principal);
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnectionPool"/> class.</summary>
    /// <param name="file">The application-owned durable database.</param>
    /// <param name="maximumSize">Maximum concurrent session count.</param>
    /// <param name="principal">Optional immutable pool identity.</param>
    public DatabaseConnectionPool(DatabaseFile file, int maximumSize, string? principal)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSize);
        _maximumSize = maximumSize;
        _create = () => new(file, principal);
    }

    /// <summary>Rents a session, waiting until capacity is available.</summary>
    /// <returns>An exclusively owned lease.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<PooledDatabaseConnection> RentAsync() => RentAsync(CancellationToken.None);

    /// <summary>Rents a session within a bounded waiting period.</summary>
    /// <param name="timeout">Maximum wait, or <see cref="Timeout.InfiniteTimeSpan"/>.</param>
    /// <returns>An exclusively owned lease.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<PooledDatabaseConnection> RentAsync(TimeSpan timeout) => RentAsync(timeout, CancellationToken.None);

    /// <summary>Rents a session, waiting until capacity is available.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>An exclusively owned lease.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<PooledDatabaseConnection> RentAsync(CancellationToken cancellationToken) => RentAsync(Timeout.InfiniteTimeSpan, cancellationToken);

    /// <summary>Rents a session within a bounded waiting period.</summary>
    /// <param name="timeout">Maximum wait, or <see cref="Timeout.InfiniteTimeSpan"/>.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>An exclusively owned lease.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The timeout is negative and is not infinite, or exceeds the timer limit.</exception>
    public ValueTask<PooledDatabaseConnection> RentAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (timeout < TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(timeout.TotalMilliseconds, uint.MaxValue - 1D);
        cancellationToken.ThrowIfCancellationRequested();
        TaskCompletionSource<PooledSession> waiter;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_waiters.Count == 0 && _borrowed < _maximumSize)
            {
                var session = TakeSession();
                _borrowed++;
                return ValueTask.FromResult(new PooledDatabaseConnection(this, session));
            }

            if (timeout == TimeSpan.Zero)
            {
                return ValueTask.FromException<PooledDatabaseConnection>(new TimeoutException());
            }

            waiter = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = _waiters.AddLast(waiter);
        }

        return AwaitSessionAsync(waiter, timeout, cancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            _disposed = true;
            while (_idle.TryDequeue(out var session))
            {
                session.Dispose();
            }

            foreach (var waiter in _waiters)
            {
                waiter.SetException(new ObjectDisposedException(nameof(DatabaseConnectionPool)));
            }

            _waiters.Clear();
        }

        return ValueTask.CompletedTask;
    }

    /// <summary>Returns a reset session or discards an unhealthy session.</summary>
    /// <param name="session">Session previously rented from this pool.</param>
    /// <param name="healthy">Whether reset completed successfully.</param>
    internal void Return(PooledSession session, bool healthy)
    {
        lock (_gate)
        {
            _borrowed--;

            if (_disposed || !healthy || !session.IsCurrent)
            {
                session.Dispose();
            }
            else
            {
                _idle.Enqueue(session);
            }

            while (_waiters.First is { } node)
            {
                _waiters.RemoveFirst();
                try
                {
                    var next = TakeSession();
                    _borrowed++;
                    node.Value.SetResult(next);
                    break;
                }
                catch (Exception exception)
                {
                    node.Value.SetException(exception);
                }
            }
        }
    }

    /// <summary>Initializes borrower state and discards a physical session if initialization fails.</summary>
    /// <param name="session">Physical session selected for admission.</param>
    /// <returns>The initialized session.</returns>
    private static PooledSession OpenSession(PooledSession session)
    {
        try
        {
            session.Open();
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    /// <summary>Reuses a current idle session, discarding stale sessions before creation.</summary>
    /// <returns>A current physical session.</returns>
    private PooledSession TakeSession()
    {
        while (_idle.TryDequeue(out var session))
        {
            if (session.IsCurrent)
            {
                return OpenSession(session);
            }

            session.Dispose();
        }

        return OpenSession(_create());
    }

    /// <summary>Serializes cancellation and timeout with assignment. The first completion wins.</summary>
    /// <param name="waiter">Queued handoff completion.</param>
    /// <param name="timeout">Maximum waiting period.</param>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>A lease for the assigned session.</returns>
    private async ValueTask<PooledDatabaseConnection> AwaitSessionAsync(TaskCompletionSource<PooledSession> waiter, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(timeout);
        await using var cancellation = cancellationToken.Register(Cancel);
        await using var expiration = deadline.Token.Register(Expire);
        return new(this, await waiter.Task.ConfigureAwait(false));

        void Cancel()
        {
            lock (_gate)
            {
                _ = _waiters.Remove(waiter);
                _ = waiter.TrySetCanceled(cancellationToken);
            }
        }

        void Expire()
        {
            lock (_gate)
            {
                _ = _waiters.Remove(waiter);
                _ = waiter.TrySetException(new TimeoutException());
            }
        }
    }
}
