// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Materializes bounded caller-owned text queries.</summary>
[System.Diagnostics.DebuggerDisplay("Blob read")]
[MemoryDiagnoser]
public class BlobReadBenchmarks
{
    /// <summary>Measures text projection and materialization.</summary>
    /// <returns>Materialized SQL result.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> Read()
    {
        const int Limit = 1024;
        await using var stream = new MemoryStream("caller supplied UTF8"u8.ToArray());
        return await stream.QueryBlobReadAsync("SELECT content, size FROM read_text('input')", "example", null, Limit, CancellationToken.None).ToArrayAsync();
    }
}
