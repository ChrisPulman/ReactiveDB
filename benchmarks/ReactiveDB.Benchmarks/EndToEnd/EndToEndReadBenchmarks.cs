// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Point, range, nonselective and concurrent reads from a recovered durable database.</summary>
[Config(typeof(EndToEndConfig))]
[DebuggerDisplay("Orders = {Orders}")]
public class EndToEndReadBenchmarks
{
    /// <summary>Concurrent readers in the concurrent workload.</summary>
    private const int Readers = 4;

    /// <summary>Workloads for the selected size.</summary>
    private EndToEndWorkloads _workloads = null!;

    /// <summary>Loaded store.</summary>
    private EndToEndStore _store = null!;

    /// <summary>Gets or sets the order count; customers are one eighth of this.</summary>
    [Params(1024, 16_384)]
    public int Orders { get; set; }

    /// <summary>Loads, checkpoints and reopens the dataset so reads use recovered state.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _workloads = new(Orders);
        _store = await EndToEndStore.CreateAsync(_workloads, false).ConfigureAwait(false);
        await _store.ReopenAsync().ConfigureAwait(false);
    }

    /// <summary>Runs 64 single-key queries, half of which match no row.</summary>
    /// <returns>Verified digest.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<ResultDigest> PointReads() => _workloads.PointReadsAsync(_store.Require().Current);

    /// <summary>Runs the point queries on four readers sharing one snapshot.</summary>
    /// <returns>Combined verified digest.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<ResultDigest> ConcurrentPointReads() => _workloads.ConcurrentPointReadsAsync(_store.Require().Current, Readers);

    /// <summary>Reads one sixteenth of the keys.</summary>
    /// <returns>Verified digest.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<ResultDigest> RangeRead() => _workloads.RangeReadAsync(_store.Require().Current);

    /// <summary>Reads every order through a predicate.</summary>
    /// <returns>Verified digest.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<ResultDigest> NonselectiveScan() => _workloads.ScanAsync(_store.Require().Current);

    /// <summary>Deletes benchmark storage.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CleanupAsync() => _store.DisposeAsync().AsTask();
}
