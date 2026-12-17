// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text.Json;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures cancellation polling against whole-array checkpoint serialization.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Rows = {RowCount}")]
public class TableCheckpointCancellationBenchmarks
{
    /// <summary>Representative checkpoint size.</summary>
    private const int RowCount = 10_000;

    /// <summary>Representative checkpoint rows.</summary>
    private readonly int[] _rows = new int[RowCount];

    /// <summary>Encodes the original whole-array contract.</summary>
    /// <returns>Materialized output size.</returns>
    [Benchmark(Baseline = true)]
    public int WholeArray()
    {
        var payload = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(payload))
        {
            JsonSerializer.Serialize(writer, _rows, JournalJsonContext.Default.Int32Array);
        }

        return payload.WrittenCount;
    }

    /// <summary>Encodes with a cancellation boundary between row callbacks.</summary>
    /// <returns>Materialized output size.</returns>
    [Benchmark]
    public int CancellableRows()
    {
        using var cancellation = new CancellationTokenSource();
        var payload = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(payload))
        {
            TableCheckpointCodec.Write(writer, _rows, JournalJsonContext.Default.Int32Array, cancellation.Token);
        }

        return payload.WrittenCount;
    }
}
