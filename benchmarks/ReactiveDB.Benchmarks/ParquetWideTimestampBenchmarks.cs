// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures conversion of a wide epoch timestamp.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Wide timestamp")]
public class ParquetWideTimestampBenchmarks
{
    /// <summary>Converts a wide timestamp and materializes the result.</summary>
    /// <returns>The exact timestamp.</returns>
    [Benchmark]
    public object ConvertEpoch()
    {
        const int width = 12;
        const int physical = 7;
        const int logical = 10;
        const int timestamp = 8;
        const int nanos = 3;
        var field = new Dictionary<int, object>
        {
            [2] = width,
            [logical] = new Dictionary<int, object> { [timestamp] = new Dictionary<int, object> { [1] = true, [2] = new Dictionary<int, object> { [nanos] = new Dictionary<int, object>() } } },
            };
        var bytes = new byte[width];
        bytes[0] = 1;
        object?[] values = [bytes];
        _ = Parquet.ReadConvertTimestamp(field, physical, values);
        return values[0]!;
    }
}
