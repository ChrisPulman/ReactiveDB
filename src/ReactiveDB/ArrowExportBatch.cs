// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>A disposable reference to one pooled, independently readable Arrow IPC stream.</summary>
/// <remarks>
/// Keep a reference alive for the entire read. Give each concurrent consumer its own
/// reference through <see cref="Retain"/>. Release all references before requesting
/// the next batch. Disposing the enumerator does not release a consumer's reference.
/// </remarks>
[System.Diagnostics.DebuggerDisplay("Rows = {RowCount}, Disposed = {_disposed}")]
public sealed class ArrowExportBatch : IDisposable
{
    /// <summary>Shared storage and reference count.</summary>
    private readonly Storage _storage;

    /// <summary>Whether this particular reference has been released.</summary>
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ArrowExportBatch"/> class.</summary>
    /// <param name="owner">Transferred pooled memory.</param>
    /// <param name="length">Encoded stream length in bytes.</param>
    /// <param name="rowCount">Rows in the stream.</param>
    internal ArrowExportBatch(IMemoryOwner<byte> owner, int length, int rowCount)
        : this(new Storage(owner, length), rowCount)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ArrowExportBatch"/> class.</summary>
    /// <param name="storage">Shared encoded stream.</param>
    /// <param name="rowCount">Rows in the stream.</param>
    private ArrowExportBatch(Storage storage, int rowCount)
    {
        _storage = storage;
        RowCount = rowCount;
    }

    /// <summary>Gets the number of rows in the stream.</summary>
    public int RowCount { get; }

    /// <summary>Gets the encoded stream, valid until this reference is disposed.</summary>
    /// <exception cref="ObjectDisposedException">This reference has been released.</exception>
    public ReadOnlyMemory<byte> Memory
    {
        get
        {
            lock (_storage.Gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _storage.Bytes;
            }
        }
    }

    /// <summary>Gets the completion of the final return to the pool.</summary>
    internal Task Released => _storage.Completion.Task;

    /// <summary>Retains the same stream without copying its bytes.</summary>
    /// <returns>An independent reference that the caller must dispose.</returns>
    /// <exception cref="ObjectDisposedException">This reference has been released.</exception>
    public ArrowExportBatch Retain()
    {
        lock (_storage.Gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var retained = new ArrowExportBatch(_storage, RowCount);
            _storage.References = checked(_storage.References + 1);
            return retained;
        }
    }

    /// <summary>Releases this reference once and returns the cleared buffer on final release.</summary>
    public void Dispose()
    {
        lock (_storage.Gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _storage.References--;
            if (_storage.References != 0)
            {
                return;
            }
        }

        _storage.Dispose();
    }

    /// <summary>Owns the encoded bytes until the final consumer releases its reference.</summary>
    private sealed class Storage : IDisposable
    {
        /// <summary>The pooled buffer.</summary>
        private readonly IMemoryOwner<byte> _owner;

        /// <summary>Initializes a new instance of the <see cref="Storage"/> class.</summary>
        /// <param name="owner">Transferred buffer.</param>
        /// <param name="length">Bytes used by the encoder.</param>
        internal Storage(IMemoryOwner<byte> owner, int length)
        {
            _owner = owner;
            Bytes = owner.Memory[..length];
        }

        /// <summary>Gets the lock protecting acquisition and release.</summary>
        internal Lock Gate { get; } = new();

        /// <summary>Gets the signal for the waiting producer.</summary>
        internal TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets the encoded portion of the rental.</summary>
        internal Memory<byte> Bytes { get; private set; }

        /// <summary>Gets or sets the number of live references under the shared lock.</summary>
        internal int References { get; set; } = 1;

        /// <summary>Clears and returns the buffer before resuming the producer.</summary>
        public void Dispose()
        {
            try
            {
                using (_owner)
                {
                    Bytes.Span.Clear();
                }
            }
            finally
            {
                Bytes = default;
                Completion.SetResult();
            }
        }
    }
}
