// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures shared Unicode document tokenization and allocation.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Unicode full-text tokenization")]
public class FullTextTokenizerBenchmarks
{
    /// <summary>Representative multilingual document with combining sequences.</summary>
    private const string Document = "The Café serves crème brûlée and e\u0301clairs. Ελληνικά 中文 𐐀 😀 a\u0903 b\u20dd.";

    /// <summary>Tokenizer retaining all words.</summary>
    private readonly FullTextTokenizer _all = new(FullTextTokenizer.CurrentVersion, true, true, []);

    /// <summary>Tokenizer omitting common normalized words.</summary>
    private readonly FullTextTokenizer _filtered = new(FullTextTokenizer.CurrentVersion, true, true, ["the", "and", "café"]);

    /// <summary>Materializes every normalized token.</summary>
    /// <returns>Number of materialized tokens.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int AllWords() => _all.Tokenize(Document, CancellationToken.None).Count;

    /// <summary>Materializes normalized tokens after stopword filtering.</summary>
    /// <returns>Number of materialized tokens.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int Stopwords() => _filtered.Tokenize(Document, CancellationToken.None).Count;
}
