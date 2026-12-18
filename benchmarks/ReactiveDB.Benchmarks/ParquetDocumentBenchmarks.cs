// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures document annotation materialization.</summary>
[MemoryDiagnoser]
public class ParquetDocumentBenchmarks
{
    /// <summary>Materializes validated JSON values.</summary>
    /// <returns>The converted batch.</returns>
    [Benchmark]
    public object?[] JsonBatch()
    {
        const int batchSize = 1024;
        const int binary = 6;
        const int logical = 10;
        const int json = 12;
        var field = new Dictionary<int, object> { [logical] = new Dictionary<int, object> { [json] = new Dictionary<int, object>() } };
        var values = new object?[batchSize];
        Array.Fill(values, "{\"a\":1,\"b\":null}"u8.ToArray());
        _ = Parquet.ReadDocuments(field, binary, values);
        return values;
    }
}
