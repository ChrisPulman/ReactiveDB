// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Combines integer bounds with per-chunk split-block probes.</summary>
public static partial class Parquet
{
    /// <summary>Binds an equality literal to its physical bytes once per scan.</summary>
    /// <param name="columns">Per-scan probes, or null if disabled.</param>
    /// <param name="column">Column ordinal.</param>
    /// <param name="physical">Signed storage type.</param>
    /// <param name="path">Expected column path.</param>
    /// <param name="value">Signed comparison literal.</param>
    /// <returns>Probe result shared with this comparison, when representable.</returns>
    private static BloomCandidate? PlanBloom(Dictionary<int, BloomColumn>? columns, int column, long physical, byte[] path, long value)
    {
        if (columns is null || (physical == 1 && value is < int.MinValue or > int.MaxValue))
        {
            return null;
        }

        Span<byte> bytes = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        var hash = ParquetBloomFilter.Hash(physical == 1 ? bytes[..sizeof(int)] : bytes);
        ref var probes = ref CollectionsMarshal.GetValueRefOrAddDefault(columns, column, out _);
        probes ??= new(physical, path);
        var candidate = new BloomCandidate(hash);
        probes.Candidates.Add(candidate);
        return candidate;
    }

    /// <summary>Checks statistics first and repeats the same Boolean proof with validated Bloom exclusions.</summary>
    /// <param name="source">Seekable file.</param>
    /// <param name="footerStart">Exclusive end of file data.</param>
    /// <param name="group">Current row group.</param>
    /// <param name="filter">Bound exclusion proof.</param>
    /// <param name="columns">Optional equality probes by ordinal.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Whether the group cannot contribute a matching row.</returns>
    private static async ValueTask<bool> ExcludeGroupAsync(
        Stream source,
        long footerStart,
        Dictionary<int, object> group,
        Func<Dictionary<int, object>, bool> filter,
        Dictionary<int, BloomColumn> columns,
        CancellationToken token)
    {
        foreach (var column in columns.Values)
        {
            ResetCandidates(column.Candidates);
        }

        if (filter(group))
        {
            return true;
        }

        foreach (var (ordinal, column) in columns)
        {
            var detail = PruningDetail(ReadList(group, 1)[ordinal], column.Physical, column.Path);
            if (detail is null || !detail.ContainsKey(BloomOffsetField))
            {
                continue;
            }

            await ProbeBlocksAsync(source, detail, footerStart, column.Candidates, token).ConfigureAwait(false);
            if (filter(group))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A single literal with a decision scoped to the current group.</summary>
    /// <param name="hash">Hash of the physical comparison value.</param>
    private sealed class BloomCandidate(ulong hash)
    {
        /// <summary>Gets the split-block hash.</summary>
        internal ulong Hash { get; } = hash;

        /// <summary>Gets or sets a proof of absence for the current group.</summary>
        internal bool Absent { get; set; }
    }

    /// <summary>Groups literal probes sharing the same column chunk.</summary>
    /// <param name="physical">Expected physical type.</param>
    /// <param name="path">Expected column name bytes.</param>
    private sealed class BloomColumn(long physical, byte[] path)
    {
        /// <summary>Gets the expected physical type.</summary>
        internal long Physical { get; } = physical;

        /// <summary>Gets the expected column name bytes.</summary>
        internal byte[] Path { get; } = path;

        /// <summary>Gets the comparisons bound to this column.</summary>
        internal List<BloomCandidate> Candidates { get; } = [];
    }
}
