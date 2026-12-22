// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares application scalar callbacks of different arities over generated SQL rows.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Application scalar callback arity")]
public class ApplicationScalarBenchmarks
{
    /// <summary>Number of callback invocations per measurement.</summary>
    private const int RowCount = 4096;

    /// <summary>Database owning the application extension.</summary>
    private Database _database = null!;

    /// <summary>Registers and loads callbacks outside measurement.</summary>
    /// <returns>Setup completion.</returns>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var functions = new[]
        {
            ApplicationScalarFunction.Create<long, long>("app_unary", static value => value),
            ApplicationScalarFunction.Create<long, long, long>("app_binary", static (first, second) => first + second),
            ApplicationScalarFunction.Create("app_four", [typeof(long), typeof(long), typeof(long), typeof(long)], typeof(long), static (values, _) => (long)values[0]!),
            ApplicationScalarFunction.Create(
                "app_wide",
                [
                    typeof(long), typeof(long), typeof(long), typeof(long),
                    typeof(long), typeof(long), typeof(long), typeof(long),
                    typeof(long), typeof(long), typeof(long), typeof(long),
                    typeof(long), typeof(long), typeof(long), typeof(long),
                ],
                typeof(long),
                static (values, _) => (long)values[0]!),
        };
        _database = new([new ApplicationScalarExtension("bench_scalars", "1.0.0", functions)]);
        _ = await _database.ExecuteSqlAsync("INSTALL bench_scalars", CancellationToken.None);
        _ = await _database.ExecuteSqlAsync("LOAD bench_scalars", CancellationToken.None);
    }

    /// <summary>Materializes existing unary callback results.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Unary() => Execute("app_unary(i)");

    /// <summary>Materializes typed binary callback results.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> Binary() => Execute("app_binary(i, i)");

    /// <summary>Materializes four-argument span callback results.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> SpanFour() => Execute("app_four(i, i, i, i)");

    /// <summary>Materializes sixteen-argument span callback results.</summary>
    /// <returns>Result rows.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> SpanWide() => Execute("app_wide(i, i, i, i, i, i, i, i, i, i, i, i, i, i, i, i)");

    /// <summary>Runs the callback projection over identical generated input.</summary>
    /// <param name="expression">Application scalar expression.</param>
    /// <returns>Materialized results.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ValueTask<IReadOnlyDictionary<string, object?>[]> Execute(string expression) =>
        _database.Current.QuerySql($"SELECT {expression} AS value FROM range({RowCount}) t(i)", CancellationToken.None).ToArrayAsync();
}
