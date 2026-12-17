// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;
using ReactiveUI.Primitives;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures initial cold query observation materialization.</summary>
[MemoryDiagnoser]
public class QueryObservationBenchmarks
{
    /// <summary>Materializes the first observed committed result.</summary>
    /// <returns>The result row count.</returns>
    [Benchmark]
    public async Task<int> Observe()
    {
        var result = await new Database().ObserveQuery("SELECT range AS value FROM range(1024)", CancellationToken.None).Take(1).CollectArrayAsync();
        return result[0].Rows.Length;
    }
}
