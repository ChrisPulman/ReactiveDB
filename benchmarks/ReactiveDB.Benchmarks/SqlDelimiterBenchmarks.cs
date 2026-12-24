// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures schema recovery and quoted SQL list parsing.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("SQL delimiter scans")]
public class SqlDelimiterBenchmarks
{
    /// <summary>Declaration persisted by the process-kill recovery drill.</summary>
    private const string Declaration = "id BIGINT PRIMARY KEY, payload VARCHAR";

    /// <summary>Mixed SQL expressions containing punctuation and doubled quotes.</summary>
    private const string Projection = """coalesce(a, 'it''s,ok'), "x,""y", [1,2], {'value': (a,b)}, d""";

    /// <summary>Measures the persisted two-column schema.</summary>
    /// <returns>Parsed columns.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string[] Schema() => SqlGrammar.Split(Declaration);

    /// <summary>Measures compound projections.</summary>
    /// <returns>Top-level expressions.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string[] Expressions() => SqlGrammar.Split(Projection);

    /// <summary>Measures one nested field without materializing a string.</summary>
    /// <returns>First field length.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int FirstField() => SqlGrammar.FieldLength(Projection, 0);
}
