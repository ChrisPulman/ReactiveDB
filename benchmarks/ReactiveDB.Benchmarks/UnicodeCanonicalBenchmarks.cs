// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures managed normalization for ordinary and combining text.</summary>
[MemoryDiagnoser]
public class UnicodeCanonicalBenchmarks
{
    /// <summary>Combining sequence length.</summary>
    private const int SequenceLength = 1024;

    /// <summary>Stable adversarial input.</summary>
    private static readonly string CombiningInput = $"a{new string('\u0315', SequenceLength)}{new string('\u0300', SequenceLength)}";

    /// <summary>Normalizes an ordinary short string.</summary>
    /// <returns>Normalized text.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Ordinary() => UnicodeCanonical.Compose("mühleisen arde\u0300ch 😀");

    /// <summary>Normalizes a long combining sequence.</summary>
    /// <returns>Normalized text.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public string Combining() => UnicodeCanonical.Compose(CombiningInput);
}
