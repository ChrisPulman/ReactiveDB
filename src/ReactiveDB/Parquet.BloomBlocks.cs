// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Probes only the split blocks needed for optional Bloom pruning.</summary>
public static partial class Parquet
{
    /// <summary>Marks candidates absent only when a validated filter excludes them.</summary>
    /// <param name="source">Seekable caller-owned file.</param>
    /// <param name="detail">Column metadata containing the optional filter location.</param>
    /// <param name="footerStart">First footer byte.</param>
    /// <param name="candidates">Hashed equality candidates for this column chunk.</param>
    /// <param name="token">Operation cancellation.</param>
    /// <returns>Completion after probing or retaining all candidates.</returns>
    /// <exception cref="IOException">The source reports an I/O failure other than truncation.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    private static async ValueTask ProbeBlocksAsync(
        Stream source,
        Dictionary<int, object> detail,
        long footerStart,
        List<BloomCandidate> candidates,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var (offset, size) = await ReadBloomHeaderAsync(source, detail, footerStart, token).ConfigureAwait(false);
            var bytes = new byte[BloomBlockBytes];
            if (candidates.Count == 1)
            {
                var single = candidates[0];
                source.Position = offset + ParquetBloomFilter.BlockOffset(single.Hash, size);
                await source.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                single.Absent = !ParquetBloomFilter.BlockContains(bytes, single.Hash);
                return;
            }

            var blocks = new Dictionary<int, List<BloomCandidate>>();
            foreach (var candidate in candidates)
            {
                token.ThrowIfCancellationRequested();
                var blockOffset = ParquetBloomFilter.BlockOffset(candidate.Hash, size);
                ref var group = ref CollectionsMarshal.GetValueRefOrAddDefault(blocks, blockOffset, out _);
                group ??= [];
                group.Add(candidate);
            }

            foreach (var (blockOffset, group) in blocks)
            {
                token.ThrowIfCancellationRequested();
                source.Position = offset + blockOffset;
                await source.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
                foreach (var candidate in group)
                {
                    token.ThrowIfCancellationRequested();
                    candidate.Absent = !ParquetBloomFilter.BlockContains(bytes, candidate.Hash);
                }
            }

            token.ThrowIfCancellationRequested();
        }
        catch (Exception exception) when (exception is FormatException or EndOfStreamException)
        {
            ResetCandidates(candidates);
        }
    }

    /// <summary>Retains every candidate when optional Bloom data cannot be trusted.</summary>
    /// <param name="candidates">Candidates for the affected filter.</param>
    private static void ResetCandidates(List<BloomCandidate> candidates)
    {
        foreach (var candidate in candidates)
        {
            candidate.Absent = false;
        }
    }
}
