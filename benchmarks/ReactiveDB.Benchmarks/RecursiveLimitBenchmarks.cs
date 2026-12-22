// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares ordinary recursion with default and configured row limits.</summary>
[System.Diagnostics.DebuggerDisplay("Recursive query {Query}")]
[MemoryDiagnoser]
public class RecursiveLimitBenchmarks
{
    /// <summary>Generates one seed and one thousand recursive rounds.</summary>
    private const string Query = "WITH RECURSIVE t(n) AS (SELECT 0 UNION ALL SELECT n + 1 AS n FROM t WHERE n < 1000) SELECT n FROM t";

    /// <summary>Handle with the default recursive row limit.</summary>
    private readonly Database _default = new();

    /// <summary>Handle with an explicitly configured recursive row limit.</summary>
    private readonly Database _configured = new();

    /// <summary>Configures the row limit outside the measured operation.</summary>
    /// <returns>Setup task.</returns>
    [GlobalSetup]
    public async Task SetupAsync() =>
        _ = await _configured.ExecuteSqlAsync("SET recursive_max_rows = 1001", CancellationToken.None).ConfigureAwait(false);

    /// <summary>Measures one thousand recursive rounds using the default limit.</summary>
    /// <returns>Generated row count.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> DefaultLimit() => _default.Current.QuerySql(Query, CancellationToken.None).CountAsync();

    /// <summary>Measures one thousand recursive rounds using the configured limit.</summary>
    /// <returns>Generated row count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> ConfiguredLimit() => _configured.Current.QuerySql(Query, CancellationToken.None).CountAsync();
}
