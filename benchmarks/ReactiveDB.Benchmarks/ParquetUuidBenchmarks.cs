// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures UUID logical conversion after page decoding.</summary>
[MemoryDiagnoser]
public class ParquetUuidBenchmarks
{
    /// <summary>Fixed byte array physical type.</summary>
    private const int PhysicalFixed = 7;

    /// <summary>UUID byte width.</summary>
    private const int UuidWidth = 16;

    /// <summary>Converts and materializes a UUID batch.</summary>
    /// <returns>The converted values.</returns>
    [Benchmark]
    public object?[] ConvertBatch()
    {
        var field = new Dictionary<int, object> { [10] = new Dictionary<int, object> { [14] = new Dictionary<int, object>() } };
        var bytes = Convert.FromHexString("00112233445566778899AABBCCDDEEFF");
        var values = new object?[1024];
        Array.Fill(values, bytes);
        _ = Parquet.ReadUuid(field, PhysicalFixed, UuidWidth, values);
        return values;
    }
}
