// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares streaming copies of one constant with the general constant row source.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Repeat {Reading} for {Copies} rows")]
public class SqlRepeatBenchmarks
{
    /// <summary>Number of generated readings.</summary>
    private const int Copies = 4096;

    /// <summary>Repeated reading.</summary>
    private const int Reading = 42;

    /// <summary>Shared read snapshot.</summary>
    private readonly DatabaseSnapshot _snapshot = new Database().Current;

    /// <summary>Checks both sums before measurement.</summary>
    /// <returns>The verification task.</returns>
    /// <exception cref="InvalidOperationException">A scan produced an incorrect sum.</exception>
    [GlobalSetup]
    public async Task VerifyAsync()
    {
        const int expected = Copies * Reading;
        if (await RowAsync().ConfigureAwait(false) != expected || await ScalarAsync().ConfigureAwait(false) != expected)
        {
            throw new InvalidOperationException("Repeated readings produced an incorrect sum.");
        }
    }

    /// <summary>Scans one field through the general repeated row relation.</summary>
    /// <returns>Sum of the generated readings.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> RowAsync() => SumAsync("SELECT column0 AS v FROM repeat_row(42, num_rows=4096)");

    /// <summary>Scans the equivalent repeated scalar relation.</summary>
    /// <returns>Sum of the generated readings.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> ScalarAsync() => SumAsync("SELECT repeat AS v FROM repeat(42,4096)");

    /// <summary>Consumes each projected value exactly once.</summary>
    /// <param name="sql">Source statement.</param>
    /// <returns>Sum of the readings.</returns>
    private async ValueTask<int> SumAsync(string sql)
    {
        var sum = 0;
        await foreach (var row in _snapshot.QuerySql(sql, CancellationToken.None).ConfigureAwait(false))
        {
            sum += (int)row["v"]!;
        }

        return sum;
    }
}
