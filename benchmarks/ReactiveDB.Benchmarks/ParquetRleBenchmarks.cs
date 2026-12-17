// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures managed level and dictionary index hybrid encoding.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Parquet hybrid codec")]
public class ParquetRleBenchmarks
{
    /// <summary>Number of input values.</summary>
    private const int ValueCount = 4096;

    /// <summary>Values per repeated run.</summary>
    private const int RunSize = 64;

    /// <summary>Dictionary cardinality.</summary>
    private const int Cardinality = 8;

    /// <summary>Encoded bit width.</summary>
    private const int BitWidth = 3;

    /// <summary>Input values.</summary>
    private readonly uint[] _values = CreateValues();

    /// <summary>Encoded input.</summary>
    private readonly byte[] _encoded = ParquetRle.Encode(CreateValues(), BitWidth);

    /// <summary>Encodes repeated index runs.</summary>
    /// <returns>The materialized encoded payload.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public byte[] Encode() => ParquetRle.Encode(_values, BitWidth);

    /// <summary>Decodes repeated index runs.</summary>
    /// <returns>The materialized indices.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public uint[] Decode() => ParquetRle.Decode(_encoded, BitWidth, ValueCount);

    /// <summary>Creates repeated dictionary indices.</summary>
    /// <returns>The input values.</returns>
    private static uint[] CreateValues()
    {
        var values = new uint[ValueCount];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (uint)(i / RunSize % Cardinality);
        }

        return values;
    }
}
