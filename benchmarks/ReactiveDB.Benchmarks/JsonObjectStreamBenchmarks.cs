// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized whole-document streaming queries.</summary>
[MemoryDiagnoser]
public class JsonObjectStreamBenchmarks
{
    /// <summary>Maximum document size.</summary>
    private const int Limit = 1024;

    /// <summary>Executes and materializes a projected stream query.</summary>
    /// <returns>Query rows.</returns>
    [Benchmark]
    public async Task<IReadOnlyDictionary<string, object?>[]> Read()
    {
        await using var stream = new MemoryStream("[{\"v\":1},{\"v\":2}]"u8.ToArray());
        return await stream.QueryJsonObjectsAsync(Limit, "SELECT json_extract_string(json, '$.v') AS value FROM read_json_objects('input')", CancellationToken.None).ToArrayAsync();
    }
}
