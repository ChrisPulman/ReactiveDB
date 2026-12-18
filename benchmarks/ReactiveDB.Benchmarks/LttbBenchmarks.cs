// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures real SQL triangle sampling over generated coordinates.</summary>
[MemoryDiagnoser]
public class LttbBenchmarks
{
    /// <summary>Materializes one downsampled SQL result.</summary>
    /// <returns>Completed result rows.</returns>
    [Benchmark]
    public async Task<object> SampleAsync() =>
        await new Database().Current.QuerySql("SELECT lttb(i,sin(i),100 ORDER BY i) FROM range(10000) t(i)", CancellationToken.None).ToArrayAsync();
}
