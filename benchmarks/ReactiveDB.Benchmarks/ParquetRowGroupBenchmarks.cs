// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures group buffering and footer overhead on a reusable sensor data set.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Rows per group = {GroupSize}")]
public class ParquetRowGroupBenchmarks
{
    /// <summary>Number of input readings.</summary>
    private const int Count = 4096;

    /// <summary>Stable time identifier.</summary>
    private const int TimeId = 2;

    /// <summary>Stable sensor identifier and time columns.</summary>
    private static readonly ParquetField[] Fields =
    [
        ParquetField.Scalar("sensor", typeof(int)).WithFieldId(1),
        ParquetField.Time("time", ParquetTimeUnit.Milliseconds).WithFieldId(TimeId),
    ];

    /// <summary>Reusable input independent of the chosen row group size.</summary>
    private readonly IReadOnlyDictionary<string, object?>[] _rows = new IReadOnlyDictionary<string, object?>[Count];

    /// <summary>Initializes a new instance of the <see cref="ParquetRowGroupBenchmarks"/> class.</summary>
    public ParquetRowGroupBenchmarks()
    {
        for (var i = 0; i < Count; i++)
        {
            _rows[i] = new Dictionary<string, object?> { ["sensor"] = i, ["time"] = TimeOnly.FromTimeSpan(TimeSpan.FromMilliseconds(i)) };
        }
    }

    /// <summary>Gets or sets the maximum rows in a group.</summary>
    [Params(256, 1024, Count)]
    public int GroupSize { get; set; }

    /// <summary>Encodes readings without measuring destination storage.</summary>
    /// <returns>The number of encoded rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> Write() =>
        Parquet.WriteFieldsAsync(_rows.ToAsyncEnumerable(), Fields, Stream.Null, new ParquetWriteOptions { RowGroupSize = GroupSize }, CancellationToken.None);
}
