// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures materialized SQL token rows.</summary>
[MemoryDiagnoser]
public class SqlTokenizeBenchmarks
{
    /// <summary>Scans Unicode text, strings, comments and operators.</summary>
    /// <returns>Materialized token rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Tokenize() =>
        new Database().Current.QuerySql("SELECT * FROM sql_tokenize('SELECT café, ''hello'' FROM source WHERE id >= 42; -- end')", CancellationToken.None).ToArrayAsync().AsTask();
}
