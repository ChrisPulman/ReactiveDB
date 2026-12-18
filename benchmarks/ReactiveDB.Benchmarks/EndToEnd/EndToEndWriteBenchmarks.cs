// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Durable append, update and delete commits against a loaded database.</summary>
/// <remarks>Each operation makes three write-through commits and one verifying read, restoring the original rows. Each commit adds a journal segment; the store is deleted after the run.</remarks>
[Config(typeof(EndToEndConfig))]
[DebuggerDisplay("Orders = {Orders}")]
public class EndToEndWriteBenchmarks
{
    /// <summary>Workloads for the selected size.</summary>
    private EndToEndWorkloads _workloads = null!;

    /// <summary>Loaded store.</summary>
    private EndToEndStore _store = null!;

    /// <summary>Gets or sets the order count; customers are one eighth of this.</summary>
    [Params(1024, 16_384)]
    public int Orders { get; set; }

    /// <summary>Loads and checkpoints the dataset.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _workloads = new(Orders);
        _store = await EndToEndStore.CreateAsync(_workloads, false).ConfigureAwait(false);
    }

    /// <summary>Appends 256 orders, increments them, verifies them and deletes them in separate durable commits.</summary>
    /// <returns>Verified digest.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<ResultDigest> AppendUpdateDelete() => _workloads.WriteCycleAsync(_store.Require());

    /// <summary>Deletes benchmark storage.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CleanupAsync() => _store.DisposeAsync().AsTask();
}
