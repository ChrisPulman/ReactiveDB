// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Reopen latency and time to the first complete scan from a checkpoint followed by a journal tail.</summary>
[Config(typeof(EndToEndConfig))]
[DebuggerDisplay("Orders = {Orders}")]
public class EndToEndRecoveryBenchmarks
{
    /// <summary>Workloads for the selected size.</summary>
    private EndToEndWorkloads _workloads = null!;

    /// <summary>Closed store retaining checkpoint and journal files.</summary>
    private EndToEndStore _store = null!;

    /// <summary>Gets or sets the order count; customers are one eighth of this.</summary>
    [Params(1024, 16_384)]
    public int Orders { get; set; }

    /// <summary>Writes the checkpoint and sixteen journal commits, then closes the database.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        _workloads = new(Orders);
        _store = await EndToEndStore.CreateAsync(_workloads, true).ConfigureAwait(false);
        await _store.CloseAsync().ConfigureAwait(false);
    }

    /// <summary>Opens, replays, scans every order and closes.</summary>
    /// <returns>Verified digest.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<ResultDigest> ReopenAndScan() => _workloads.RecoverAsync(_store.Path);

    /// <summary>Deletes benchmark storage.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task CleanupAsync() => _store.DisposeAsync().AsTask();
}
