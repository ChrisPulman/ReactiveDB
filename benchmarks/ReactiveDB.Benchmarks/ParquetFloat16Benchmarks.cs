// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures FLOAT16 logical conversion after page decoding.</summary>
[MemoryDiagnoser]
public class ParquetFloat16Benchmarks
{
    /// <summary>Fixed byte array physical type.</summary>
    private const int PhysicalFixed = 7;

    /// <summary>FLOAT16 byte width.</summary>
    private const int Float16Width = 2;

    /// <summary>Converts and materializes a FLOAT16 batch.</summary>
    /// <returns>The converted values.</returns>
    [Benchmark]
    public object?[] ConvertBatch()
    {
        var field = new Dictionary<int, object> { [10] = new Dictionary<int, object> { [15] = new Dictionary<int, object>() } };
        var bytes = Convert.FromHexString("003C");
        var values = new object?[1024];
        Array.Fill(values, bytes);
        _ = Parquet.ReadFloat16(field, PhysicalFixed, Float16Width, values);
        return values;
    }
}
