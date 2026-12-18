// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures ranking when source relevance increases instead of matching final order.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Ascending BM25 scores")]
public class Bm25AscendingBenchmarks
{
    /// <summary>Corpus size.</summary>
    private const int DocumentCount = 10_000;

    /// <summary>Maximum term frequency.</summary>
    private const int MaximumFrequency = 64;

    /// <summary>Saturation parameter.</summary>
    private const double Saturation = 1.2;

    /// <summary>Normalization parameter.</summary>
    private const double Normalization = 0.75;

    /// <summary>Immutable posting snapshot.</summary>
    private Bm25PostingIndex _index = null!;

    /// <summary>Creates documents in increasing term frequency order with fixed lengths.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var documents = new KeyValuePair<object, IReadOnlyList<string>>[DocumentCount];
        for (var ordinal = 0; ordinal < documents.Length; ordinal++)
        {
            var frequency = 1 + (ordinal * MaximumFrequency / DocumentCount);
            var tokens = new string[MaximumFrequency];
            for (var position = 0; position < tokens.Length; position++)
            {
                tokens[position] = position < frequency ? "match" : "filler";
            }

            documents[ordinal] = new(ordinal, tokens);
        }

        _index = new(documents, CancellationToken.None);
    }

    /// <summary>Materializes scores that arrive in ascending source order.</summary>
    /// <returns>Ranked documents.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<KeyValuePair<object, double>> Search() => _index.Search([["match"]], false, Saturation, Normalization, CancellationToken.None);
}
