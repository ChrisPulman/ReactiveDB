// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures bounded raw physical chunk loading.</summary>
[MemoryDiagnoser]
public class ParquetNestedChunkBenchmarks
{
    /// <summary>Loads and consumes the actual physical bytes.</summary>
    /// <returns>The materialized chunk byte count.</returns>
    [Benchmark]
    public async Task<int> Load()
    {
        const int size = 8;
        const int repeated = 2;
        const int offset = 4;
        await using var stream = new MemoryStream(new byte[size]);
        var field = new Dictionary<int, object> { [1] = 1, [3] = repeated };
        var detail = new Dictionary<int, object> { [1] = 1, [3] = new List<object> { "x"u8.ToArray() }, [4] = 0, [5] = 1, [7] = offset, [9] = offset };
        var leaf = new ParquetNestedLeaf(0, 1, 0, ["x"], 1, 1, [1]);
        var result = await Parquet.ReadNestedChunkAsync(stream, field, new Dictionary<int, object> { [3] = detail }, leaf, 1, size, CancellationToken.None);
        return result.Data.Length;
    }
}
