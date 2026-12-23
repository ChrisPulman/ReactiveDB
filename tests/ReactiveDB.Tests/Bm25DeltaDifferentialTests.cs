// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares incremental full-text snapshots with freshly rebuilt corpora.</summary>
public sealed class Bm25DeltaDifferentialTests
{
    /// <summary>Number of deterministic mutations.</summary>
    private const int MutationCount = 120;

    /// <summary>Bounded key space, forcing repeated replacements and removals.</summary>
    private const int KeyCount = 23;

    /// <summary>Relative tolerance for independently ordered score computations.</summary>
    private const double Tolerance = 0.000000000001;

    /// <summary>Texts with repeated terms, empty documents, normalization and stopword gaps.</summary>
    private static readonly string[] Texts =
    [
        "red fox red fox", "blue dog", "red the fox", string.Empty, "CAFÉ red",
        "fox red red", "green green", "fox the red dog", "  ", "the",
    ];

    /// <summary>Literal, phrase, Boolean, stopword and absent-term search expressions.</summary>
    private static readonly string[] Queries =
    [
        "red", "fox", "\"red fox\"", "\"fox red\"", "\"red red\"", "red AND blue",
        "red OR dog", "NOT fox", "fox AND NOT red", "café", "\"red the fox\"", "missing",
    ];

    /// <summary>Varying scoring settings exercise document frequency and length normalization.</summary>
    private static readonly (double Saturation, double Normalization)[] Settings = [(1.2, 0.75), (0, 0), (2, 1)];

    /// <summary>Each delta and the previous immutable snapshot match separate rebuilt indexes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MutationsMatchRebuild()
    {
        var tokenizer = new FullTextTokenizer(FullTextTokenizer.CurrentVersion, true, true, ["the"]);
        var documents = new Dictionary<int, string>();
        var current = Build(documents, tokenizer);
        var queries = new FullTextQueryNode[Queries.Length];
        for (var index = 0; index < Queries.Length; index++)
        {
            queries[index] = FullTextQueryParser.Parse(Queries[index], CancellationToken.None);
        }

        for (var step = 0; step < MutationCount; step++)
        {
            var previous = current;
            var before = Build(documents, tokenizer);
            var (removed, added) = Mutate(documents, step);
            current = current.Apply(removed, added, CancellationToken.None);
            var rebuilt = Build(documents, tokenizer);
            await CompareAsync(current, rebuilt, queries);
            await CompareAsync(previous, before, queries);
        }

        var keys = new List<object>(documents.Count);
        foreach (var key in documents.Keys)
        {
            keys.Add(key);
        }

        var emptied = current.Apply(keys, [], CancellationToken.None);
        documents.Clear();
        await CompareAsync(emptied, Build(documents, tokenizer), queries);
    }

    /// <summary>Removes, replaces and reinserts keys in a deterministic bounded sequence.</summary>
    /// <param name="documents">Current reference documents, updated in place.</param>
    /// <param name="step">Mutation number.</param>
    /// <returns>Removed keys and new text entries.</returns>
    private static (object[] Removed, KeyValuePair<object, string>[] Added) Mutate(Dictionary<int, string> documents, int step)
    {
        const int keyStride = 7;
        const int deletePeriod = 5;
        const int multiPeriod = 7;
        var key = (step * keyStride) % KeyCount;
        var removed = new List<object> { key };
        var added = new List<KeyValuePair<object, string>>();
        _ = documents.Remove(key);
        if (step % deletePeriod != 0)
        {
            Add(documents, added, key, step);
        }

        if (step % multiPeriod == 0)
        {
            var other = (key + 1) % KeyCount;
            removed.Add(other);
            _ = documents.Remove(other);
            Add(documents, added, other, step + 1);
        }

        return ([.. removed], [.. added]);
    }

    /// <summary>Records one addition in the delta and the reference corpus.</summary>
    /// <param name="documents">Reference documents.</param>
    /// <param name="added">Delta additions.</param>
    /// <param name="key">Document key.</param>
    /// <param name="step">Text selector.</param>
    private static void Add(Dictionary<int, string> documents, List<KeyValuePair<object, string>> added, int key, int step)
    {
        var text = Texts[step % Texts.Length];
        documents.Add(key, text);
        added.Add(new(key, text));
    }

    /// <summary>Builds an independent index from current document text.</summary>
    /// <param name="documents">Reference documents.</param>
    /// <param name="tokenizer">Shared analysis configuration.</param>
    /// <returns>Fresh index.</returns>
    private static FullTextExpressionIndex Build(Dictionary<int, string> documents, FullTextTokenizer tokenizer)
    {
        var entries = new List<KeyValuePair<object, string>>(documents.Count);
        foreach (var (key, value) in documents)
        {
            entries.Add(new(key, value));
        }

        return new(entries, tokenizer, CancellationToken.None);
    }

    /// <summary>Compares every returned key and score without relying on tie ordering.</summary>
    /// <param name="actual">Incremental snapshot.</param>
    /// <param name="expected">Rebuilt snapshot.</param>
    /// <param name="queries">Parsed expressions.</param>
    /// <returns>Test completion.</returns>
    private static async Task CompareAsync(FullTextExpressionIndex actual, FullTextExpressionIndex expected, FullTextQueryNode[] queries)
    {
        foreach (var query in queries)
        {
            foreach (var (saturation, normalization) in Settings)
            {
                var actualHits = actual.Search(query, saturation, normalization, CancellationToken.None);
                var expectedHits = new Dictionary<object, double>();
                foreach (var hit in expected.Search(query, saturation, normalization, CancellationToken.None))
                {
                    expectedHits.Add(hit.Key, hit.Value);
                }

                await Assert.That(actualHits.Count).IsEqualTo(expectedHits.Count);
                foreach (var hit in actualHits)
                {
                    await Assert.That(expectedHits.TryGetValue(hit.Key, out var score)).IsTrue();
                    await Assert.That(Math.Abs(hit.Value - score) <= Tolerance * Math.Max(1, Math.Abs(score))).IsTrue();
                }
            }
        }
    }
}
