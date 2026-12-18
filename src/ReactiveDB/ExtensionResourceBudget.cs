// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Atomically accounts memory and concurrent work before callbacks execute.</summary>
internal sealed class ExtensionResourceBudget
{
    /// <summary>Maximum bytes in this account.</summary>
    private readonly long _memoryLimit;

    /// <summary>Maximum concurrent reservations.</summary>
    private readonly int _concurrencyLimit;

    /// <summary>Protects both counters together.</summary>
    private readonly Lock _gate = new();

    /// <summary>Currently reserved bytes.</summary>
    private long _memory;

    /// <summary>Currently reserved work slots.</summary>
    private int _concurrency;

    /// <summary>Initializes a new instance of the <see cref="ExtensionResourceBudget"/> class.</summary>
    /// <param name="memoryLimit">Maximum bytes.</param>
    /// <param name="concurrencyLimit">Maximum simultaneous reservations.</param>
    internal ExtensionResourceBudget(long memoryLimit, int concurrencyLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(memoryLimit);
        ArgumentOutOfRangeException.ThrowIfNegative(concurrencyLimit);
        _memoryLimit = memoryLimit;
        _concurrencyLimit = concurrencyLimit;
    }

    /// <summary>Gets an atomic accounting snapshot.</summary>
    internal (long MemoryBytes, int Concurrency) Usage
    {
        get
        {
            lock (_gate)
            {
                return (_memory, _concurrency);
            }
        }
    }

    /// <summary>Reserves both dimensions atomically or leaves both unchanged.</summary>
    /// <param name="memoryBytes">Nonnegative bytes to reserve.</param>
    /// <returns>An idempotent release lease.</returns>
    /// <exception cref="InvalidOperationException">The resource budget is exhausted.</exception>
    internal IDisposable Reserve(long memoryBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(memoryBytes);
        lock (_gate)
        {
            if (memoryBytes > _memoryLimit - _memory || _concurrency >= _concurrencyLimit)
            {
                throw new InvalidOperationException("ExtensionResourceLimit");
            }

            var lease = new Lease(this, memoryBytes);
            _memory += memoryBytes;
            _concurrency++;
            return lease;
        }
    }

    /// <summary>Releases the reservation exactly once through its lease.</summary>
    /// <param name="memoryBytes">Reserved bytes.</param>
    private void Release(long memoryBytes)
    {
        lock (_gate)
        {
            _memory -= memoryBytes;
            _concurrency--;
        }
    }

    /// <summary>Owns one atomic reservation.</summary>
    /// <param name="owner">Owning account.</param>
    /// <param name="memoryBytes">Reserved bytes.</param>
    private sealed class Lease(ExtensionResourceBudget owner, long memoryBytes) : IDisposable
    {
        /// <summary>Account cleared atomically on release.</summary>
        private ExtensionResourceBudget? _owner = owner;

        /// <summary>Releases once even when disposal races.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Release(memoryBytes);
    }
}
