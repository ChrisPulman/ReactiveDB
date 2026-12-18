// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures execution lease acquisition and final asynchronous retirement.</summary>
[MemoryDiagnoser]
public class AsyncServiceLeaseBenchmarks
{
    /// <summary>Acquires and releases an execution reference and retires the owner.</summary>
    /// <returns>The asynchronous benchmark operation.</returns>
    [Benchmark]
    public async Task AcquireReleaseRetire()
    {
        var owner = new AsyncServiceLeaseManager<object>(new object(), static _ => ValueTask.CompletedTask);
        await using (var lease = owner.Acquire())
        {
            _ = lease.Service;
        }

        await owner.DisposeAsync();
    }
}
