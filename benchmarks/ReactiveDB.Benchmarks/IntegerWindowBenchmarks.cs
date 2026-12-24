// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares span window aggregation with independent scalar frame recalculation.</summary>
[System.Diagnostics.DebuggerDisplay("Preceding = {Preceding}, Following = {Following}")]
[MemoryDiagnoser]
public class IntegerWindowBenchmarks
{
    /// <summary>Rows including null lanes and partial validity words.</summary>
    private const int Rows = 4099;

    /// <summary>Validity bits per word.</summary>
    private const int WordBits = 64;

    /// <summary>Null lane interval.</summary>
    private const int NullInterval = 7;

    /// <summary>Generated physical values.</summary>
    private int[] _values = [];

    /// <summary>Physical validity mask.</summary>
    private ulong[] _validity = [];

    /// <summary>Borrowed input batch.</summary>
    private IntegerBatch _batch;

    /// <summary>Reusable output buffer.</summary>
    private IntegerWindow[] _output = [];

    /// <summary>Gets or sets preceding frame width.</summary>
    [Params(16, 256)]
    public int Preceding { get; set; }

    /// <summary>Gets or sets following frame width.</summary>
    [Params(0, 8)]
    public int Following { get; set; }

    /// <summary>Generates signed nullable input and validates every output against the scalar oracle.</summary>
    /// <exception cref="InvalidOperationException">The rolling results differ from scalar recalculation.</exception>
    [GlobalSetup]
    public void Setup()
    {
        const int modulus = 101;
        const int center = 50;
        _values = new int[Rows];
        _validity = new ulong[(Rows + WordBits - 1) / WordBits];
        _output = new IntegerWindow[Rows];
        for (var index = 0; index < Rows; index++)
        {
            _values[index] = (index % modulus) - center;
            if (index % NullInterval != 0)
            {
                _validity[index / WordBits] |= 1UL << (index % WordBits);
            }
        }

        _batch = new(_values, _validity, null);
        _ = Recalculate();
        var expected = (IntegerWindow[])_output.Clone();
        _ = SpanWindows();
        for (var index = 0; index < Rows; index++)
        {
            if (_output[index] != expected[index])
            {
                throw new InvalidOperationException("Window benchmark outputs differ.");
            }
        }
    }

    /// <summary>Recalculates every frame independently with scalar comparisons.</summary>
    /// <returns>Final window to keep the computation observable.</returns>
    [Benchmark(Baseline = true)]
    public IntegerWindow Recalculate()
    {
        for (var row = 0; row < Rows; row++)
        {
            var start = Math.Max(0, row - Preceding);
            var end = Math.Min(Rows - 1, row + Following);
            var count = 0;
            long sum = 0;
            int? minimum = null;
            int? maximum = null;
            for (var index = start; index <= end; index++)
            {
                if ((_validity[index / WordBits] & (1UL << (index % WordBits))) == 0)
                {
                    continue;
                }

                var value = _values[index];
                count++;
                sum += value;
                minimum = minimum.HasValue ? Math.Min(minimum.Value, value) : value;
                maximum = maximum.HasValue ? Math.Max(maximum.Value, value) : value;
            }

            _output[row] = new(end - start + 1, count, count == 0 ? null : sum, minimum, maximum);
        }

        return _output[^1];
    }

    /// <summary>Writes all frames into the same reusable span destination.</summary>
    /// <returns>Final window to keep the computation observable.</returns>
    [Benchmark]
    public IntegerWindow SpanWindows()
    {
        _batch.WriteWindows(Preceding, Following, _output);
        return _output[^1];
    }
}
