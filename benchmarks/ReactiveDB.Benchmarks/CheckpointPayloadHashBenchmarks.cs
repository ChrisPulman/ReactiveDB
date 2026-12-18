// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures whole checkpoint image hashing.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Checkpoint payload hash")]
public class CheckpointPayloadHashBenchmarks
{
    /// <summary>Multi-batch checkpoint payload.</summary>
    private readonly byte[] _payload = new byte[131_073];

    /// <summary>Authenticates every payload byte.</summary>
    /// <returns>Materialized digest.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<byte[]> HashImage() => JournalRecoveryWork.HashAsync(_payload, CancellationToken.None);
}
