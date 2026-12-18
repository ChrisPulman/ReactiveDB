// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures immutable posting construction and materialized ranked article searches.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("{ArticleCount} articles")]
public class Bm25PostingIndexBenchmarks
{
    /// <summary>Default saturation.</summary>
    private const double Saturation = 1.2;

    /// <summary>Default normalization.</summary>
    private const double Normalization = 0.75;

    /// <summary>Fixture article length.</summary>
    private const int TokenCount = 64;

    /// <summary>Article vocabulary.</summary>
    private static readonly string[] Vocabulary = ["red", "fox", "blue", "whale", "forest", "ocean", "article", "science"];

    /// <summary>Multiword query.</summary>
    private static readonly IReadOnlyList<IReadOnlyList<string>> Terms = [["fox"], ["science"]];

    /// <summary>Adjacent phrase query.</summary>
    private static readonly IReadOnlyList<IReadOnlyList<string>> Phrase = [["red", "fox"]];

    /// <summary>Source articles.</summary>
    private KeyValuePair<object, IReadOnlyList<string>>[] _documents = [];

    /// <summary>Reusable immutable index.</summary>
    private Bm25PostingIndex _index = null!;

    /// <summary>Gets or sets article count.</summary>
    [Params(1000, 10_000)]
    public int ArticleCount { get; set; }

    /// <summary>Creates deterministic pretokenized synthetic articles.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _documents = new KeyValuePair<object, IReadOnlyList<string>>[ArticleCount];
        for (var article = 0; article < ArticleCount; article++)
        {
            var tokens = new string[TokenCount];
            for (var position = 0; position < tokens.Length; position++)
            {
                tokens[position] = Vocabulary[(article + position) % Vocabulary.Length];
            }

            _documents[article] = new(article, tokens);
        }

        _index = new(_documents, CancellationToken.None);
    }

    /// <summary>Builds a fresh immutable posting snapshot.</summary>
    /// <returns>The materialized document count.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Build() => new Bm25PostingIndex(_documents, CancellationToken.None).DocumentCount;

    /// <summary>Materializes disjunctive multiword relevance scores.</summary>
    /// <returns>Ranked documents and scores.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<KeyValuePair<object, double>> Multiword() => _index.Search(Terms, false, Saturation, Normalization, CancellationToken.None);

    /// <summary>Materializes conjunctive multiword relevance scores.</summary>
    /// <returns>Ranked documents and scores.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<KeyValuePair<object, double>> Conjunctive() => _index.Search(Terms, true, Saturation, Normalization, CancellationToken.None);

    /// <summary>Materializes positional phrase relevance scores.</summary>
    /// <returns>Ranked documents and scores.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IReadOnlyList<KeyValuePair<object, double>> PhraseSearch() => _index.Search(Phrase, true, Saturation, Normalization, CancellationToken.None);
}
