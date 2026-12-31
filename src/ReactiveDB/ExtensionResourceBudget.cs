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
    /// <exception cref="ExtensionException">The resource budget is exhausted.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal IDisposable Reserve(long memoryBytes) => Reserve(memoryBytes, 1);

    /// <summary>Reserves memory and zero or more work slots atomically or leaves both unchanged.</summary>
    /// <param name="memoryBytes">Nonnegative bytes to reserve.</param>
    /// <param name="slots">Concurrent operations to reserve.</param>
    /// <returns>An idempotent release lease.</returns>
    /// <exception cref="ExtensionException">The resource budget is exhausted.</exception>
    internal IDisposable Reserve(long memoryBytes, int slots)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(memoryBytes);
        lock (_gate)
        {
            if (memoryBytes > _memoryLimit - _memory || slots > _concurrencyLimit - _concurrency)
            {
                throw new ExtensionException(ExtensionErrorCode.ResourceLimit, null, ExtensionPhase.Activation, "The memory or concurrency limit of the host policy is exhausted.");
            }

            var lease = new Lease(this, memoryBytes, slots);
            _memory += memoryBytes;
            _concurrency += slots;
            return lease;
        }
    }

    /// <summary>Releases the reservation exactly once through its lease.</summary>
    /// <param name="memoryBytes">Reserved bytes.</param>
    /// <param name="slots">Reserved operations.</param>
    private void Release(long memoryBytes, int slots)
    {
        lock (_gate)
        {
            _memory -= memoryBytes;
            _concurrency -= slots;
        }
    }

    /// <summary>Owns one atomic reservation.</summary>
    /// <param name="owner">Owning account.</param>
    /// <param name="memoryBytes">Reserved bytes.</param>
    /// <param name="slots">Reserved operations.</param>
    private sealed class Lease(ExtensionResourceBudget owner, long memoryBytes, int slots) : IDisposable
    {
        /// <summary>Account cleared atomically on release.</summary>
        private ExtensionResourceBudget? _owner = owner;

        /// <summary>Releases once even when disposal races.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Release(memoryBytes, slots);
    }
}
