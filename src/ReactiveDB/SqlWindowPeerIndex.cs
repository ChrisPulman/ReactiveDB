// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Indexes peer group boundaries in sorted window input.</summary>
internal sealed class SqlWindowPeerIndex
{
    /// <summary>Absolute starts of peer groups, followed by the input end.</summary>
    private readonly int[] _starts;

    /// <summary>Number of peer groups before the sentinel.</summary>
    private readonly int _count;

    /// <summary>Initializes a new instance of the <see cref="SqlWindowPeerIndex"/> class.</summary>
    /// <param name="indices">Sorted input row indices.</param>
    /// <param name="peers">Comparison including both partition and peer keys.</param>
    /// <param name="token">Cancellation token for constructing the index.</param>
    internal SqlWindowPeerIndex(int[] indices, Comparison<int> peers, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _starts = GC.AllocateUninitializedArray<int>(checked(indices.Length + 1));
        var count = 0;
        for (var position = 0; position < indices.Length; position++)
        {
            token.ThrowIfCancellationRequested();
            if (position != 0 && peers(indices[position - 1], indices[position]) == 0)
            {
                continue;
            }

            _starts[count] = position;
            count++;
        }

        _starts[count] = indices.Length;
        _count = count;
    }

    /// <summary>Resolves a signed group displacement within a partition.</summary>
    /// <param name="first">Absolute start of the current peer group.</param>
    /// <param name="start">Absolute partition start.</param>
    /// <param name="end">Exclusive absolute partition end.</param>
    /// <param name="offset">Signed peer group displacement.</param>
    /// <param name="upper">Whether to return the displaced group's exclusive end.</param>
    /// <returns>A boundary clipped to the partition.</returns>
    internal int Boundary(int first, int start, int end, long offset, bool upper)
    {
        if (start == end)
        {
            return start;
        }

        var current = Array.BinarySearch(_starts, 0, _count, first);
        if (offset < -current)
        {
            return start;
        }

        if (offset >= _count - current)
        {
            return end;
        }

        return Math.Clamp(_starts[(int)(current + offset) + (upper ? 1 : 0)], start, end);
    }
}
