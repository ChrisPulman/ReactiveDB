// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures partition preparation and interpolation for ordered and shuffled coordinates.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Shuffled = {Shuffled}")]
public class FillIndexBenchmarks
{
    /// <summary>Number of rows in the partition.</summary>
    private const int RecordCount = 1024;

    /// <summary>Multiplier that permutes the coordinate range.</summary>
    private const int ShuffleMultiplier = 73;

    /// <summary>Interval between missing samples.</summary>
    private const int NullInterval = 3;

    /// <summary>Input rows for the selected coordinate order.</summary>
    private readonly List<(int X, object? Y)> _rows = [];

    /// <summary>Identity mapping from partition positions to input rows.</summary>
    private readonly int[] _indices = new int[RecordCount];

    /// <summary>Gets or sets a value indicating whether coordinates are shuffled.</summary>
    [Params(false, true)]
    public bool Shuffled { get; set; }

    /// <summary>Prepares the partition and verifies its interpolated checksum.</summary>
    /// <exception cref="InvalidOperationException">The interpolation checksum is incorrect.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _rows.Clear();
        for (var i = 0; i < RecordCount; i++)
        {
            var coordinate = Shuffled ? (i * ShuffleMultiplier) % RecordCount : i;
            _rows.Add((coordinate, i % NullInterval == 0 ? null : coordinate));
            _indices[i] = i;
        }

        const int divisor = 2;
        if (EvaluatePartition() != (RecordCount * (RecordCount - 1L) / divisor))
        {
            throw new InvalidOperationException("Unexpected fill checksum.");
        }
    }

    /// <summary>Creates an index and evaluates every position in the partition.</summary>
    /// <returns>Sum of the original and interpolated values.</returns>
    [Benchmark]
    public long EvaluatePartition()
    {
        var index = new SqlFillIndex<(int X, object? Y)>(static row => row.Y, static row => row.X, CancellationToken.None);
        var frame = new SqlWindowCall<(int X, object? Y)>.Frame(_rows, _indices, 0, RecordCount, 0, RecordCount, 0, 1, 0, RecordCount, default);
        long sum = 0;
        for (var i = 0; i < RecordCount; i++)
        {
            sum += (int)index.Evaluate(frame with { Position = i })!;
        }

        return sum;
    }
}
