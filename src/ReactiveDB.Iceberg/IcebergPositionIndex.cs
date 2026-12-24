// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Indexes position deletes by their ordinal data file path.</summary>
internal sealed class IcebergPositionIndex
{
    /// <summary>The maximum number of distinct file positions retained by default.</summary>
    private const int DefaultLimit = 1_000_000;

    /// <summary>The position sequences grouped by opaque file path.</summary>
    private readonly Dictionary<(IcebergPartition Partition, string Path), Dictionary<long, long>> _paths = [];

    /// <summary>The maximum number of distinct file positions.</summary>
    private readonly int _limit;

    /// <summary>The number of distinct file positions retained.</summary>
    private int _count;

    /// <summary>Initializes a new instance of the <see cref="IcebergPositionIndex"/> class.</summary>
    /// <param name="limit">The maximum number of distinct file positions.</param>
    internal IcebergPositionIndex(int limit = DefaultLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        _limit = limit;
    }

    /// <summary>Retains the highest delete sequence for a file position.</summary>
    /// <param name="path">The validated, opaque data file path.</param>
    /// <param name="position">The validated row position.</param>
    /// <param name="sequence">The validated delete sequence.</param>
    /// <param name="partition">The data file partition identity.</param>
    /// <exception cref="InvalidDataException">Adding a distinct position would exceed the limit.</exception>
    internal void Add(string path, long position, long sequence, IcebergPartition partition = default)
    {
        if (_paths.TryGetValue((partition, path), out var positions) && positions.TryGetValue(position, out var previous))
        {
            if (sequence > previous)
            {
                positions[position] = sequence;
            }

            return;
        }

        if (_count >= _limit)
        {
            throw new InvalidDataException("Iceberg position deletes exceed the distinct position limit.");
        }

        if (positions is null)
        {
            positions = [];
            _paths.Add((partition, path), positions);
        }

        positions.Add(position, sequence);
        _count++;
    }

    /// <summary>Finds the indexed positions for an exact file path.</summary>
    /// <param name="path">The validated, opaque data file path.</param>
    /// <param name="partition">The data file partition identity.</param>
    /// <returns>The position sequences, or <see langword="null"/> when the path is absent.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Dictionary<long, long>? Find(string path, IcebergPartition partition = default) => _paths.GetValueOrDefault((partition, path));
}
