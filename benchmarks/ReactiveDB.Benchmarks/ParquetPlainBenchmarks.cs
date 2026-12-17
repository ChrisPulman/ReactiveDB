// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized PLAIN integer encoding and decoding.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("PLAIN integer round trip")]
public class ParquetPlainBenchmarks
{
    /// <summary>Input values.</summary>
    private readonly object[] _values = CreateValues();

    /// <summary>Materializes a complete value round trip.</summary>
    /// <returns>The decoded values.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public object[] RoundTrip() => ParquetPlain.Decode("INT32", ParquetPlain.Encode("INT32", _values), _values.Length);

    /// <summary>Materializes boolean encoding across byte boundaries.</summary>
    /// <returns>Encoded boolean bytes.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public byte[] Booleans() => ParquetPlain.Encode("BOOLEAN", [true, false, true, false, true, false, true, false, true]);

    /// <summary>Creates input values.</summary>
    /// <returns>Integer values.</returns>
    private static object[] CreateValues()
    {
        const int count = 1024;
        var values = new object[count];
        for (var i = 0; i < count; i++)
        {
            values[i] = i;
        }

        return values;
    }
}
