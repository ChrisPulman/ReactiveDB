// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Join and aggregation queries over a recovered durable database.</summary>
[Config(typeof(EndToEndConfig))]
[DebuggerDisplay("Orders = {Orders}")]
public class EndToEndAnalyticsBenchmarks
{
    /// <summary>Workloads for the selected size.</summary>
    private EndToEndWorkloads _workloads = null!;

    /// <summary>Loaded store.</summary>
    private EndToEndStore _store = null!;

    /// <summary>Gets or sets the order count; customers are one eighth of this.</summary>
    [Params(1024, 16_384)]
    public int Orders { get; set; }

    /// <summary>Loads, checkpoints and reopens the dataset.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _workloads = new(Orders);
        _store = await EndToEndStore.CreateAsync(_workloads, false).ConfigureAwait(false);
        await _store.ReopenAsync().ConfigureAwait(false);
    }

    /// <summary>Equality join of orders to customers, excluding orphan orders.</summary>
    /// <returns>Verified digest.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<ResultDigest> InnerJoin() => _workloads.InnerJoinAsync(_store.Require().Current);

    /// <summary>Left join retaining orphan orders with a null region.</summary>
    /// <returns>Verified digest.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<ResultDigest> LeftJoin() => _workloads.LeftJoinAsync(_store.Require().Current);

    /// <summary>Hash aggregation with null-aware counting, sorted by group.</summary>
    /// <returns>Verified digest.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<ResultDigest> StatusAggregate() => _workloads.StatusAggregateAsync(_store.Require().Current);

    /// <summary>Join followed by grouped aggregation, sorted by group.</summary>
    /// <returns>Verified digest.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<ResultDigest> RegionJoinAggregate() => _workloads.RegionAggregateAsync(_store.Require().Current);

    /// <summary>Deletes benchmark storage.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CleanupAsync() => _store.DisposeAsync().AsTask();
}
