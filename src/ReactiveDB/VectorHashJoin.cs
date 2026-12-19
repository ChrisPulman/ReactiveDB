// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>A resumable typed Int64 inner hash join over logical vector rows.</summary>
/// <remarks>Nulls never match. Output follows probe order then build order. Build keys are
/// snapshotted; probe storage is borrowed and must remain unchanged until draining completes.
/// The cursor is single-consumer and output storage is owned by the caller.</remarks>
[System.Diagnostics.DebuggerDisplay("Probe row {_probeRow}")]
internal sealed class VectorHashJoin
{
    /// <summary>Non-null build keys and their logical row indices.</summary>
    private readonly Dictionary<long, List<int>> _buckets = [];

    /// <summary>Borrowed probe batch.</summary>
    private readonly VectorBatch<long> _probe;

    /// <summary>Current logical probe row.</summary>
    private int _probeRow;

    /// <summary>Next duplicate within the current bucket.</summary>
    private int _matchIndex;

    /// <summary>Initializes a new instance of the <see cref="VectorHashJoin"/> class.</summary>
    /// <param name="build">Build keys.</param>
    /// <param name="probe">Probe keys.</param>
    /// <param name="cancellationToken">Build cancellation.</param>
    internal VectorHashJoin(in VectorBatch<long> build, in VectorBatch<long> probe, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _probe = probe;
        for (var row = 0; row < build.Count; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!build.TryRead(row, out var key))
            {
                continue;
            }

            ref var rows = ref CollectionsMarshal.GetValueRefOrAddDefault(_buckets, key, out _);
            rows ??= [];

            rows.Add(row);
        }
    }

    /// <summary>Fills a bounded output batch, retaining duplicate progress for the next call.</summary>
    /// <param name="destination">Nonempty caller-owned output storage.</param>
    /// <param name="cancellationToken">Probe cancellation, checked for every row and emitted pair.</param>
    /// <returns>Written pair count; zero denotes completion.</returns>
    /// <exception cref="ArgumentException">The output span is empty.</exception>
    internal int Read(Span<VectorJoinMatch> destination, CancellationToken cancellationToken)
    {
        if (destination.IsEmpty)
        {
            throw new ArgumentException("Join output storage must be nonempty.", nameof(destination));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var written = 0;
        while (_probeRow < _probe.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_probe.TryRead(_probeRow, out var key) && _buckets.TryGetValue(key, out var rows))
            {
                while (_matchIndex < rows.Count)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    destination[written] = new(rows[_matchIndex], _probeRow);
                    written++;
                    _matchIndex++;
                    if (written == destination.Length)
                    {
                        return written;
                    }
                }
            }

            _matchIndex = 0;
            _probeRow++;
        }

        return written;
    }
}
