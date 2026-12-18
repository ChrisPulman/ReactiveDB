// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures connection stream generation over materialized SQL rows.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Connection random stream")]
public class ConnectionRandomBenchmarks
{
    /// <summary>Connection retaining its random stream between invocations.</summary>
    private readonly Database _database = new();

    /// <summary>Materializes a thousand actual random results.</summary>
    /// <returns>Computed rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> Generate() =>
        _database.Current.QuerySql("SELECT random() AS value FROM range(1000) r(i)", CancellationToken.None).ToArrayAsync().AsTask();
}
