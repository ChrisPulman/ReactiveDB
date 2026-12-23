// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks BM25 corpus statistics and snapshot order across document deltas.</summary>
public sealed class Bm25DeltaStatisticsTests
{
    /// <summary>Second token position and document count.</summary>
    private const int Two = 2;

    /// <summary>Initial document count and longer document length.</summary>
    private const int Three = 3;

    /// <summary>Initial token count.</summary>
    private const int Four = 4;

    /// <summary>Document count after insertion.</summary>
    private const int Five = 5;

    /// <summary>Score comparison tolerance.</summary>
    private const double Tolerance = 1e-12;

    /// <summary>First search term.</summary>
    private const string Cat = "cat";

    /// <summary>Other search term.</summary>
    private const string Dog = "dog";

    /// <summary>First document key.</summary>
    private const string FirstKey = "A";

    /// <summary>Second document key.</summary>
    private const string SecondKey = "B";

    /// <summary>Third document key.</summary>
    private const string ThirdKey = "C";

    /// <summary>Fourth document key.</summary>
    private const string FourthKey = "D";

    /// <summary>Fifth document key.</summary>
    private const string FifthKey = "E";

    /// <summary>Single-term search query.</summary>
    private static readonly IReadOnlyList<IReadOnlyList<string>> CatQuery = [new[] { Cat }];

    /// <summary>Insert, update and delete adjust document statistics while preserving earlier snapshots.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LengthsAndSnapshots()
    {
        var token = CancellationToken.None;
        KeyValuePair<object, IReadOnlyList<(string Text, int Position)>>[] documents =
        [
            Document(FirstKey, (Cat, 0)),
            Document(SecondKey),
            Document(ThirdKey, (Cat, 0), (Dog, 1), (Cat, Two)),
        ];
        var original = new Bm25PostingIndex(documents, token);
        var inserted = original.Apply([], [Document(FourthKey), Document(FifthKey, (Cat, 0))], token);
        (string Text, int Position)[] mutable = [(Cat, 0)];
        var updated = inserted.Apply([FirstKey, ThirdKey], [Document(ThirdKey, (Cat, 0)), new(FirstKey, mutable)], token);
        mutable[0] = (Dog, 0);
        var deleted = updated.Apply([FirstKey, FourthKey], [], token);
        var empty = deleted.Apply([SecondKey, ThirdKey, FifthKey], [], token);
        var emptyDocument = empty.Apply([], [Document("F")], token);

        await CheckStateAsync(original, Three, (double)Four / Three, "A,B,C", "A,C");
        await CheckStateAsync(inserted, Five, 1D, "A,B,C,D,E", "A,E,C");
        await CheckStateAsync(updated, Five, (double)Three / Five, "A,B,C,D,E", "A,C,E");
        await CheckStateAsync(deleted, Three, (double)Two / Three, "B,C,E", "C,E");
        await CheckStateAsync(empty, 0, 0D, string.Empty, string.Empty);
        await CheckStateAsync(emptyDocument, 1, 0D, "F", string.Empty);
        await CheckOriginalScoreAsync(original);
    }

    /// <summary>Checks document count, average length, key order and ranked tie order.</summary>
    /// <param name="index">Snapshot.</param>
    /// <param name="count">Expected document count.</param>
    /// <param name="average">Expected average token length.</param>
    /// <param name="keys">Expected source-order keys.</param>
    /// <param name="ranked">Expected search-order keys.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckStateAsync(Bm25PostingIndex index, int count, double average, string keys, string ranked)
    {
        await Assert.That(index.DocumentCount).IsEqualTo(count);
        await Assert.That(index.AverageLength).IsEqualTo(average);
        await Assert.That(string.Join(",", index.Keys)).IsEqualTo(keys);
        var hits = index.Search(CatQuery, true, 1D, 1D, CancellationToken.None);
        var result = new List<object>(hits.Count);
        foreach (var hit in hits)
        {
            result.Add(hit.Key);
        }

        await Assert.That(string.Join(",", result)).IsEqualTo(ranked);
    }

    /// <summary>Verifies each initial document length and frequency through independently calculated scores.</summary>
    /// <param name="index">Original snapshot.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckOriginalScoreAsync(Bm25PostingIndex index)
    {
        const double smoothing = 0.5;
        var hits = index.Search(CatQuery, true, 1D, 1D, CancellationToken.None);
        const double average = (double)Four / Three;
        var idf = Math.Log10(1D + ((Three - Two + smoothing) / (Two + smoothing)));
        var first = idf * Two / (1D + (1D / average));
        var third = idf * Four / (Two + (Three / average));
        await Assert.That(hits.Count).IsEqualTo(Two);
        await Assert.That(Math.Abs(hits[0].Value - first)).IsLessThan(Tolerance);
        await Assert.That(Math.Abs(hits[1].Value - third)).IsLessThan(Tolerance);
    }

    /// <summary>Creates one positional document.</summary>
    /// <param name="key">Document identifier.</param>
    /// <param name="tokens">Source tokens and positions.</param>
    /// <returns>Document entry.</returns>
    private static KeyValuePair<object, IReadOnlyList<(string Text, int Position)>> Document(string key, params (string Text, int Position)[] tokens) => new(key, tokens);
}
