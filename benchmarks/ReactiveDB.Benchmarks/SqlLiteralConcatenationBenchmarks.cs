// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQL literal decoding and newline-separated segment binding.</summary>
[MemoryDiagnoser]
public class SqlLiteralConcatenationBenchmarks
{
    /// <summary>Decodes one string without a concatenation builder.</summary>
    /// <returns>Decoded value.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Single() => SqlStringLiteral.Read("'plain text'");

    /// <summary>Decodes three segments with escaped quotes and empty text.</summary>
    /// <returns>Decoded value.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string Segments() => SqlStringLiteral.Read("'plain'\n' text''s'\r\n''");

    /// <summary>Binds and executes an expression containing concatenated strings.</summary>
    /// <returns>Result row.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>> Query() =>
        new Database().Current.QuerySql("SELECT UPPER('plain'\n' text') AS value", CancellationToken.None).SingleAsync().AsTask();
}
