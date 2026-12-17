// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures the fixed-width byte stream codec.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Parquet byte stream split codec")]
public class ParquetByteStreamSplitBenchmarks
{
    /// <summary>Physical type name.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>Number of physical values.</summary>
    private const int Count = 4096;

    /// <summary>Input values.</summary>
    private readonly object[] _values = CreateValues();

    /// <summary>Encoded values.</summary>
    private readonly byte[] _encoded = ParquetByteStreamSplit.Encode(DoubleType, CreateValues());

    /// <summary>Encodes values.</summary>
    /// <returns>Encoded bytes.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte[] Encode() => ParquetByteStreamSplit.Encode(DoubleType, _values);

    /// <summary>Decodes values.</summary>
    /// <returns>Decoded values.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object[] Decode() => ParquetByteStreamSplit.Decode(DoubleType, _encoded, Count);

    /// <summary>Creates input values.</summary>
    /// <returns>Boxed physical values.</returns>
    private static object[] CreateValues()
    {
        var values = new object[Count];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (double)i;
        }

        return values;
    }
}
