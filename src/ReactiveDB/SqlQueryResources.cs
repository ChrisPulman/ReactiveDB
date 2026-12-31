// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Tracks the bounded memory and temporary disk resources owned by one SQL query.</summary>
internal sealed class SqlQueryResources : IDisposable
{
    /// <summary>Serializes query accounting and ownership changes.</summary>
    private readonly Lock _gate = new();

    /// <summary>Maximum retained working-memory bytes.</summary>
    private readonly long _memoryBudgetBytes;

    /// <summary>Maximum concurrently reserved spill bytes.</summary>
    private readonly long _spillBudgetBytes;

    /// <summary>Handles owned by this query until their runs are consumed.</summary>
    private readonly Dictionary<string, FileStream> _spillFiles = [];

    /// <summary>Cleanup errors retained for query diagnostics.</summary>
    private readonly List<Exception> _cleanupFailures = [];

    /// <summary>Current working-memory reservation.</summary>
    private long _memoryReservedBytes;

    /// <summary>Highest concurrent working-memory reservation.</summary>
    private long _peakMemoryReservedBytes;

    /// <summary>Current spill-space reservation.</summary>
    private long _spillReservedBytes;

    /// <summary>Highest concurrent spill-space reservation.</summary>
    private long _peakSpillReservedBytes;

    /// <summary>Total spill bytes successfully written.</summary>
    private long _spillBytesWritten;

    /// <summary>Whether query resources have been disposed.</summary>
    private bool _disposed;

    /// <summary>Whether this account created its spill directory.</summary>
    private bool _directoryCreated;

    /// <summary>Initializes a new instance of the <see cref="SqlQueryResources"/> class.</summary>
    /// <param name="memoryBudgetBytes">Maximum concurrently reserved working memory.</param>
    /// <param name="spillBudgetBytes">Maximum concurrently reserved spill storage.</param>
    /// <param name="spillRoot">Optional configured parent for the query directory.</param>
    /// <param name="protectSpill">Whether spill files must be encrypted.</param>
    /// <param name="lease">Part of a shared budget that this account leaves on disposal, or null.</param>
    /// <exception cref="ArgumentOutOfRangeException">A budget is negative.</exception>
    internal SqlQueryResources(long memoryBudgetBytes, long spillBudgetBytes, string? spillRoot = null, bool protectSpill = false, MemoryLease? lease = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(memoryBudgetBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(spillBudgetBytes);
        _memoryBudgetBytes = memoryBudgetBytes;
        _spillBudgetBytes = spillBudgetBytes;
        ProtectSpill = protectSpill;
        Lease = lease;
        SpillDirectory = Path.Combine(spillRoot ?? Path.GetTempPath(), $"reactivedb-query-{Guid.NewGuid():N}");
    }

    /// <summary>Gets the directory reserved for this query's spill files.</summary>
    internal string SpillDirectory { get; }

    /// <summary>Gets a value indicating whether spill files must be encrypted.</summary>
    internal bool ProtectSpill { get; }

    /// <summary>Gets the part of the shared budget that covers all reservations, or null.</summary>
    internal MemoryLease? Lease { get; private set; }

    /// <summary>Gets the bytes that can still be reserved, also by other statements with the same lease.</summary>
    internal long AvailableMemoryBytes
    {
        get
        {
            lock (_gate)
            {
                var available = _memoryBudgetBytes - _memoryReservedBytes;
                return Lease is null ? available : Math.Min(available, Lease.AvailableBytes);
            }
        }
    }

    /// <summary>Gets the total retained byte budget.</summary>
    internal long MemoryBudgetBytes => _memoryBudgetBytes;

    /// <summary>Gets the currently reserved memory bytes.</summary>
    internal long MemoryReservedBytes
    {
        get
        {
            lock (_gate)
            {
                return _memoryReservedBytes;
            }
        }
    }

    /// <summary>Gets the highest concurrent memory reservation.</summary>
    internal long PeakMemoryReservedBytes
    {
        get
        {
            lock (_gate)
            {
                return _peakMemoryReservedBytes;
            }
        }
    }

    /// <summary>Gets the currently reserved spill bytes.</summary>
    internal long SpillReservedBytes
    {
        get
        {
            lock (_gate)
            {
                return _spillReservedBytes;
            }
        }
    }

    /// <summary>Gets the highest concurrent spill reservation.</summary>
    internal long PeakSpillReservedBytes
    {
        get
        {
            lock (_gate)
            {
                return _peakSpillReservedBytes;
            }
        }
    }

    /// <summary>Gets the total number of bytes successfully written to spill files.</summary>
    internal long SpillBytesWritten
    {
        get
        {
            lock (_gate)
            {
                return _spillBytesWritten;
            }
        }
    }

    /// <summary>Gets the number of spill files owned by this query.</summary>
    internal int OwnedSpillFileCount
    {
        get
        {
            lock (_gate)
            {
                return _spillFiles.Count;
            }
        }
    }

    /// <summary>Gets cleanup failures observed while releasing query-owned resources.</summary>
    internal IReadOnlyList<Exception> CleanupFailures
    {
        get
        {
            lock (_gate)
            {
                return _cleanupFailures;
            }
        }
    }

    /// <summary>Releases query-owned files and reservations.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            // The shared budget gets its bytes back even when a file cannot be closed.
            var lease = Lease;
            Lease = null;
            lease?.Leave(_memoryReservedBytes);
            _memoryReservedBytes = 0;
            foreach (var stream in _spillFiles.Values)
            {
                stream.Dispose();
            }

            _spillFiles.Clear();
            DeleteSpillDirectory();
            _spillReservedBytes = 0;
            _disposed = true;
        }
    }

    /// <summary>Attempts to reserve memory without exceeding this query's memory budget.</summary>
    /// <param name="bytes">Number of bytes to reserve.</param>
    /// <returns><see langword="true"/> when the reservation was granted.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The requested byte count is negative.</exception>
    /// <exception cref="ObjectDisposedException">The query resources have been disposed.</exception>
    internal bool TryReserve(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (bytes > _memoryBudgetBytes - _memoryReservedBytes || Lease?.TryReserve(bytes) == false)
            {
                return false;
            }

            _memoryReservedBytes += bytes;
            _peakMemoryReservedBytes = Math.Max(_peakMemoryReservedBytes, _memoryReservedBytes);
            return true;
        }
    }

    /// <summary>Releases a previously granted memory reservation.</summary>
    /// <param name="bytes">Number of bytes to release.</param>
    /// <exception cref="ArgumentOutOfRangeException">The byte count is negative.</exception>
    /// <exception cref="InvalidOperationException">The release exceeds current reservations.</exception>
    internal void Release(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (bytes > _memoryReservedBytes)
            {
                throw new InvalidOperationException("The memory release exceeds the current reservation.");
            }

            _memoryReservedBytes -= bytes;
            Lease?.Release(bytes);
        }
    }

    /// <summary>Attempts to reserve disk space without exceeding this query's spill budget.</summary>
    /// <param name="bytes">Number of bytes to reserve.</param>
    /// <returns><see langword="true"/> when the reservation was granted.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The requested byte count is negative.</exception>
    /// <exception cref="ObjectDisposedException">The query resources have been disposed.</exception>
    internal bool TryReserveSpill(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (bytes > _spillBudgetBytes - _spillReservedBytes)
            {
                return false;
            }

            _spillReservedBytes += bytes;
            _peakSpillReservedBytes = Math.Max(_peakSpillReservedBytes, _spillReservedBytes);
            return true;
        }
    }

    /// <summary>Releases previously reserved spill space.</summary>
    /// <param name="bytes">Number of bytes to release.</param>
    /// <exception cref="ArgumentOutOfRangeException">The byte count is negative.</exception>
    /// <exception cref="InvalidOperationException">The release exceeds current reservations.</exception>
    internal void ReleaseSpill(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (bytes > _spillReservedBytes)
            {
                throw new InvalidOperationException("The spill release exceeds the current reservation.");
            }

            _spillReservedBytes -= bytes;
        }
    }

    /// <summary>Adds bytes to the cumulative spill write count after a successful write.</summary>
    /// <param name="bytes">Number of bytes written.</param>
    /// <exception cref="ArgumentOutOfRangeException">The byte count is negative.</exception>
    /// <exception cref="ObjectDisposedException">The query resources have been disposed.</exception>
    /// <exception cref="OverflowException">The cumulative byte count exceeds the supported range.</exception>
    internal void RecordSpillWrite(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _spillBytesWritten = checked(_spillBytesWritten + bytes);
        }
    }

    /// <summary>Creates an exclusive spill handle whose lifetime owns its temporary path.</summary>
    /// <param name="path">Generated path inside the query directory.</param>
    /// <returns>Buffered, delete-on-close file handle.</returns>
    internal FileStream OpenSpillFile(string path)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_directoryCreated)
            {
                SqlSpillAccess.Host.CreateDirectory(SpillDirectory);
                _directoryCreated = true;
            }

            var stream = new FileStream(path, SqlSpillAccess.Host.CreateOptions());
            _spillFiles.Add(path, stream);
            return stream;
        }
    }

    /// <summary>Closes an owned spill handle and returns its disk reservation.</summary>
    /// <param name="path">Generated path of the owned file.</param>
    /// <param name="bytes">The reservation held by the file.</param>
    internal void CloseSpillFile(string path, long bytes)
    {
        lock (_gate)
        {
            if (_spillFiles.Remove(path, out var stream))
            {
                stream.Dispose();
                _spillReservedBytes -= bytes;
            }

            if (_spillFiles.Count == 0)
            {
                DeleteSpillDirectory();
            }
        }
    }

    /// <summary>Deletes the empty owned directory without hiding a query error.</summary>
    private void DeleteSpillDirectory()
    {
        if (_directoryCreated)
        {
            try
            {
                FileReplacement.DeleteEmptyDirectory(SpillDirectory);
                _directoryCreated = false;
            }
            catch (Exception error)
            {
                _cleanupFailures.Add(error);
            }
        }
    }
}
