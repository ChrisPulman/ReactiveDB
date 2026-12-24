// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using ReactiveDB.Tests;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares invocation-local storage with identical operand, cancellation and result checks.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQLite calibration")]
public class SqliteFunctionBenchmarks
{
    /// <summary>Fixture reading.</summary>
    private const long Reading = 7;

    /// <summary>Fixture scale.</summary>
    private const long Scale = 2;

    /// <summary>Calibrated result.</summary>
    private const long Expected = Reading * Scale;

    /// <summary>Already-decoded fields.</summary>
    private readonly SqliteLogicalRow _row = new(1, [Reading, Scale]);

    /// <summary>Application callback used in every variant.</summary>
    private readonly ApplicationScalarCallback _multiply = static (values, _) => (long?)values[0] * (long?)values[1];

    /// <summary>Identical argument readers for every path.</summary>
    private readonly Func<SqliteLogicalRow, object?>[] _readers = [static row => row.Values[0], static row => row.Values[1]];

    /// <summary>Bound SQLite function evaluator.</summary>
    private Func<SqliteLogicalRow, object?> _evaluate = static _ => null;

    /// <summary>Reference evaluator using per-call argument arrays.</summary>
    private Func<SqliteLogicalRow, object?> _array = static _ => null;

    /// <summary>Reference evaluator using the full expression budget.</summary>
    private Func<SqliteLogicalRow, object?> _full = static _ => null;

    /// <summary>Binds application callbacks and verifies the common result before measurement.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The expected calibration differs.</exception>
    [GlobalSetup]
    public async Task BindAsync()
    {
        await using var stream = new MemoryStream(SqliteFunctionFixture.Data(), false);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        snapshot.RegisterFunction("calibrate", _readers.Length, _multiply);
        var callback = _multiply;
        var readers = _readers;
        var token = CancellationToken.None;
        _evaluate = snapshot.CaptureFunctions(token).Bind("calibrate", readers);
        _array = row => SqliteFunctionScope.Invoke(callback, readers, row, new object?[readers.Length], token);
        _full = row =>
        {
            FullBuffer values = default;
            return SqliteFunctionScope.Invoke(callback, readers, row, values[..readers.Length], token);
        };
        if (WithArgumentArray() is not Expected || BoundFunction() is not Expected || FullInline() is not Expected)
        {
            throw new InvalidOperationException("Unexpected calibration result.");
        }
    }

    /// <summary>Calls the calibration function using a fresh argument array.</summary>
    /// <returns>Calibrated value.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? WithArgumentArray() => _array(_row);

    /// <summary>Evaluates the production function with invocation-local storage.</summary>
    /// <returns>Calibrated value.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? BoundFunction() => _evaluate(_row);

    /// <summary>Evaluates the same callback with the full expression budget.</summary>
    /// <returns>Calibrated value.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? FullInline() => _full(_row);

    /// <summary>Original full-size argument buffer for every invocation.</summary>
    [InlineArray(SqliteFunctionScope.MaximumNodes)]
    private struct FullBuffer
    {
        /// <summary>First argument slot.</summary>
        private object? _first;
    }
}
