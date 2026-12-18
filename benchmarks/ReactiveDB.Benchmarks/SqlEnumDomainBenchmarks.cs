// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures immutable enumeration range materialization.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL enum ranges")]
public class SqlEnumDomainBenchmarks
{
    /// <summary>Stable benchmark domain.</summary>
    private readonly SqlEnumDomain _domain = new("db", "main", "mood", ["sad", "ok", "happy"]);

    /// <summary>Materializes the complete declaration range.</summary>
    /// <returns>The ordered labels.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<string> Range() => _domain.Range(_domain.CreateValue(null), _domain.CreateValue(null));
}
