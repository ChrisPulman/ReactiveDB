// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures normalization of ordinary and newline-separated SQL string literals.</summary>
[MemoryDiagnoser]
public class SqlAdjacentLiteralBenchmarks
{
    /// <summary>SQL containing a single ordinary string literal.</summary>
    private const string OrdinarySql = "'plain text'";

    /// <summary>SQL containing adjacent string segments separated by a newline.</summary>
    private const string AdjacentSql = "'plain'\n' text'";

    /// <summary>Expected decoded value after adjacent literals are joined.</summary>
    private const string Expected = "plain text";

    /// <summary>Checks the decoded literals used by the benchmarks.</summary>
    /// <exception cref="InvalidOperationException">The decoded literals differ from the expected result.</exception>
    [GlobalSetup]
    public void Setup()
    {
        if (!string.Equals(SqlStringLiteral.Read(OrdinarySql), Expected, StringComparison.Ordinal)
            || !string.Equals(SqlStringLiteral.Read(AdjacentSql), Expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Unexpected SQL normalization result.");
        }
    }

    /// <summary>Decodes one ordinary literal.</summary>
    /// <returns>Decoded value.</returns>
    [Benchmark(Baseline = true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Ordinary() => SqlStringLiteral.Read(OrdinarySql);

    /// <summary>Decodes newline-separated literal segments.</summary>
    /// <returns>Decoded value.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Adjacent() => SqlStringLiteral.Read(AdjacentSql);
}
