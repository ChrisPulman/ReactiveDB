// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB.Tests;

/// <summary>Tracks the live byte budget and every owner disposal during Arrow export.</summary>
internal sealed class ArrowCountingPool : MemoryPool<byte>
{
    /// <summary>Serializes changes to the rental counters.</summary>
    private readonly Lock _gate = new();

    /// <summary>Bytes currently held by consumers.</summary>
    private int _bytes;

    /// <summary>Gets the largest array this pool can supply.</summary>
    public override int MaxBufferSize => Array.MaxLength;

    /// <summary>Gets the number of buffers issued.</summary>
    internal int Rentals { get; private set; }

    /// <summary>Gets the number of disposal calls, including duplicate releases.</summary>
    internal int Releases { get; private set; }

    /// <summary>Gets the balance of rentals and releases.</summary>
    internal int Outstanding => Rentals - Releases;

    /// <summary>Gets the highest simultaneous rented byte count.</summary>
    internal int PeakBytes { get; private set; }

    /// <summary>Gets a value indicating whether every returned buffer contained only zeroes.</summary>
    internal bool Cleared { get; private set; } = true;

    /// <inheritdoc/>
    public override IMemoryOwner<byte> Rent(int minBufferSize = -1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minBufferSize, -1);
        var bytes = new byte[minBufferSize == -1 ? 1 : minBufferSize];
        lock (_gate)
        {
            Rentals++;
            _bytes += bytes.Length;
            PeakBytes = Math.Max(PeakBytes, _bytes);
        }

        return new Owner(this, bytes);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // Consumers own all rentals independently of the pool.
    }

    /// <summary>Records each disposal without hiding double returns from the tests.</summary>
    /// <param name="bytes">Exact requested storage.</param>
    private void Release(byte[] bytes)
    {
        lock (_gate)
        {
            Cleared &= !bytes.AsSpan().ContainsAnyExcept((byte)0);
            _bytes -= bytes.Length;
            Releases++;
        }
    }

    /// <summary>Exposes the exact rented range and reports returns to the pool.</summary>
    /// <param name="pool">Issuing pool.</param>
    /// <param name="bytes">Rented array.</param>
    private sealed class Owner(ArrowCountingPool pool, byte[] bytes) : IMemoryOwner<byte>
    {
        /// <inheritdoc/>
        public Memory<byte> Memory => bytes;

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void Dispose() => pool.Release(bytes);
    }
}
