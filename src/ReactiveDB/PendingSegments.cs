// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Tracks the sizes of journal segments that no published checkpoint contains.</summary>
internal sealed class PendingSegments
{
    /// <summary>Keeps the count and total consistent.</summary>
    private readonly Lock _gate = new();

    /// <summary>Segments in commit order.</summary>
    private readonly Queue<(long Version, long Bytes)> _segments = new();

    /// <summary>Total size of the queued segments.</summary>
    private long _bytes;

    /// <summary>Gets the current count and total size.</summary>
    internal DatabaseJournalStatus Status
    {
        get
        {
            lock (_gate)
            {
                return new(_segments.Count, _bytes);
            }
        }
    }

    /// <summary>Records a published segment.</summary>
    /// <param name="version">Commit version, higher than all earlier ones.</param>
    /// <param name="bytes">File size.</param>
    internal void Add(long version, long bytes)
    {
        lock (_gate)
        {
            _segments.Enqueue((version, bytes));
            _bytes += bytes;
        }
    }

    /// <summary>Removes the segments that a published checkpoint contains.</summary>
    /// <param name="version">Version of the checkpoint.</param>
    internal void Cover(long version)
    {
        lock (_gate)
        {
            while (_segments.TryPeek(out var segment) && segment.Version <= version)
            {
                _ = _segments.Dequeue();
                _bytes -= segment.Bytes;
            }
        }
    }
}
