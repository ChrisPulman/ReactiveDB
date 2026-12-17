// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures timestamp value materialization.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Timestamp conversion")]
public class ParquetTimestampBenchmarks
{
    /// <summary>Timestamp format constant 0L.</summary>
    private const long TimestampNumber0L = 0L;

    /// <summary>Timestamp format constant 6.</summary>
    private const int TimestampNumber6 = 6;

    /// <summary>Timestamp format constant 10.</summary>
    private const int TimestampNumber10 = 10;

    /// <summary>Timestamp format constant 2.</summary>
    private const int TimestampNumber2 = 2;

    /// <summary>Converts a legacy microsecond timestamp batch.</summary>
    /// <returns>Materialized timestamp values.</returns>
    [Benchmark]
    public object?[] ConvertValues()
    {
        object?[] values = [TimestampNumber0L, -1L, 1L, null];
        _ = Parquet.ReadConvertTimestamp(new() { [TimestampNumber6] = TimestampNumber10 }, TimestampNumber2, values);
        return values;
    }
}
