// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures physical fallback for future logical annotations.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Future logical annotation fallback")]
public class ParquetFutureLogicalBenchmarks
{
    /// <summary>The binary physical type identifier.</summary>
    private const int BinaryType = 6;

    /// <summary>The future schema field.</summary>
    private readonly Dictionary<int, object> _field = new() { [10] = new Dictionary<int, object> { [2555] = new Dictionary<int, object>() } };

    /// <summary>The physical values.</summary>
    private readonly object?[] _values = [new byte[] { 65 }, null];

    /// <summary>Reads the physical values without interpreting the future annotation.</summary>
    /// <returns>The materialized values.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object?[] Read()
    {
        Parquet.ReadUuidOrConvert(_field, BinaryType, 0, _values);
        return _values;
    }
}
