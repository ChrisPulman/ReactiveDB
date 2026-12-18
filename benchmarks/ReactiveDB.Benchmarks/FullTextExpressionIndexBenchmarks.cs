// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures indexed Boolean expression evaluation.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Indexed corpus: {DocumentCount} documents")]
public class FullTextExpressionIndexBenchmarks
{
    /// <summary>Benchmark corpus size.</summary>
    private const int DocumentCount = 1000;

    /// <summary>Default BM25 saturation.</summary>
    private const double Saturation = 1.2;

    /// <summary>Default BM25 normalization.</summary>
    private const double Normalization = 0.75;

    /// <summary>Immutable searchable corpus.</summary>
    private readonly FullTextExpressionIndex _index = new(CreateDocuments(), new(FullTextTokenizer.CurrentVersion, true, true, []), CancellationToken.None);

    /// <summary>Corpus ordered from lower to higher term frequency.</summary>
    private readonly FullTextExpressionIndex _increasing = new(CreateIncreasingDocuments(), new(FullTextTokenizer.CurrentVersion, true, true, []), CancellationToken.None);

    /// <summary>Parsed benchmark expression.</summary>
    private readonly FullTextQueryNode _query = FullTextQueryParser.Parse("cat AND NOT bird", CancellationToken.None);

    /// <summary>Materializes matching indexed documents.</summary>
    /// <returns>Matching count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Evaluate() => _index.Search(_query, Saturation, Normalization, CancellationToken.None).Count;

    /// <summary>Materializes increasingly relevant source documents.</summary>
    /// <returns>Matching count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int IncreasingScores() => _increasing.Search(_query, Saturation, 0, CancellationToken.None).Count;

    /// <summary>Creates the alternating benchmark corpus.</summary>
    /// <returns>Documents.</returns>
    private static List<KeyValuePair<object, string>> CreateDocuments()
    {
        var documents = new List<KeyValuePair<object, string>>();
        const int alternatingPeriod = 2;
        for (var key = 0; key < DocumentCount; key++)
        {
            documents.Add(new(key, key % alternatingPeriod == 0 ? "cat dog" : "bird"));
        }

        return documents;
    }

    /// <summary>Creates documents with increasing cat term frequency.</summary>
    /// <returns>Ordered documents.</returns>
    private static List<KeyValuePair<object, string>> CreateIncreasingDocuments()
    {
        var documents = new List<KeyValuePair<object, string>>();
        var text = new System.Text.StringBuilder();
        for (var key = 1; key <= DocumentCount; key++)
        {
            _ = text.Append("cat ");
            documents.Add(new(key, text.ToString()));
        }

        return documents;
    }
}
