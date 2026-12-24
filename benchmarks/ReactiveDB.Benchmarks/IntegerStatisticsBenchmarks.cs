// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares exact scalar integer moments and regression with dense and selected batch reductions.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Integer statistics rows={RowCount}")]
public class IntegerStatisticsBenchmarks
{
    /// <summary>Physical predictor values.</summary>
    private int[] _x = [];

    /// <summary>Physical response values.</summary>
    private int[] _y = [];

    /// <summary>Sparse selection indices.</summary>
    private int[] _selection = [];

    /// <summary>Prepared dense predictor batch.</summary>
    private IntegerBatch _dense;

    /// <summary>Prepared dense response batch.</summary>
    private IntegerBatch _response;

    /// <summary>Prepared sparse predictor batch.</summary>
    private IntegerBatch _sparse;

    /// <summary>Gets or sets the physical telemetry input size.</summary>
    [Params(1024, 16_384)]
    public int RowCount { get; set; }

    /// <summary>Computes exact scalar moments for the supplied physical lanes.</summary>
    /// <param name="values">Stable integer storage.</param>
    /// <param name="selection">Optional selected physical indices.</param>
    /// <returns>Exact scalar moments.</returns>
    public static IntegerMoments Scalar(int[] values, int[]? selection)
    {
        Int128 sum = 0;
        Int128 squares = 0;
        var count = selection?.Length ?? values.Length;
        for (var lane = 0; lane < count; lane++)
        {
            var value = (Int128)values[selection is null ? lane : selection[lane]];
            sum += value;
            squares += value * value;
        }

        return new(count, sum, squares);
    }

    /// <summary>Prepares signed inputs and verifies exact dense, sparse and paired reductions.</summary>
    /// <exception cref="InvalidOperationException">Batch reductions differ from scalar exact arithmetic.</exception>
    [GlobalSetup]
    public void Setup()
    {
        const int halves = 2;
        const int stride = 4;
        const int multiplier = 3;
        _x = new int[RowCount];
        _y = new int[RowCount];
        _selection = new int[RowCount / stride];
        for (var index = 0; index < RowCount; index++)
        {
            _x[index] = index - (RowCount / halves);
            _y[index] = (_x[index] * multiplier) + 1;
        }

        for (var index = 0; index < _selection.Length; index++)
        {
            _selection[index] = index * stride;
        }

        _dense = new(_x, null, null);
        _response = new(_y, null, null);
        _sparse = new(_x, null, _selection);
        if (DenseScalar() != DenseBatch() || SparseScalar() != SparseBatch() || RegressionScalar() != RegressionBatch())
        {
            throw new InvalidOperationException("Exact integer statistics differ from scalar reference.");
        }
    }

    /// <summary>Measures dense exact moments with scalar arithmetic.</summary>
    /// <returns>Exact moments.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IntegerMoments DenseScalar() => Scalar(_x, null);

    /// <summary>Measures dense exact moments through the batch API.</summary>
    /// <returns>Exact moments.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IntegerMoments DenseBatch() => _dense.MeasureIntegers(CancellationToken.None);

    /// <summary>Measures selected-lane exact moments with scalar arithmetic.</summary>
    /// <returns>Exact moments.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IntegerMoments SparseScalar() => Scalar(_x, _selection);

    /// <summary>Measures identical selected-lane moments through the batch API.</summary>
    /// <returns>Exact moments.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IntegerMoments SparseBatch() => _sparse.MeasureIntegers(CancellationToken.None);

    /// <summary>Computes all paired sufficient statistics with one scalar traversal.</summary>
    /// <returns>Exact regression statistics.</returns>
    [Benchmark]
    public IntegerRegression RegressionScalar()
    {
        Int128 x = 0;
        Int128 y = 0;
        Int128 xx = 0;
        Int128 yy = 0;
        Int128 xy = 0;
        for (var index = 0; index < _x.Length; index++)
        {
            var a = (Int128)_x[index];
            var b = (Int128)_y[index];
            x += a;
            y += b;
            xx += a * a;
            yy += b * b;
            xy += a * b;
        }

        return new(new(_x.Length, x, xx), new(_y.Length, y, yy), xy);
    }

    /// <summary>Computes the same paired statistics through dense batch regression.</summary>
    /// <returns>Exact regression statistics.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IntegerRegression RegressionBatch() => _dense.RegressIntegers(_response, CancellationToken.None);
}
