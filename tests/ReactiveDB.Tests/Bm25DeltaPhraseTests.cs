// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks incremental positional postings and phrase scores.</summary>
public sealed class Bm25DeltaPhraseTests
{
    /// <summary>First term.</summary>
    private const string Red = "red";

    /// <summary>Second term.</summary>
    private const string Fox = "fox";

    /// <summary>Independent conjunct term.</summary>
    private const string Blue = "blue";

    /// <summary>Second document key or token position.</summary>
    private const int Two = 2;

    /// <summary>Third document key or token position.</summary>
    private const int Three = 3;

    /// <summary>Fourth document key or token position.</summary>
    private const int Four = 4;

    /// <summary>Fifth document key or token position.</summary>
    private const int Five = 5;

    /// <summary>First position in the far-offset document.</summary>
    private const int Ten = 10;

    /// <summary>Second position in the far-offset document.</summary>
    private const int Eleven = 11;

    /// <summary>Third position in the far-offset document.</summary>
    private const int Twelve = 12;

    /// <summary>BM25 saturation.</summary>
    private const double Saturation = 1.2D;

    /// <summary>BM25 length normalization.</summary>
    private const double Normalization = 0.75D;

    /// <summary>One adjacent phrase.</summary>
    private static readonly IReadOnlyList<IReadOnlyList<string>> Phrase = [new[] { Red, Fox }];

    /// <summary>A repeated adjacent phrase.</summary>
    private static readonly IReadOnlyList<IReadOnlyList<string>> Repeated = [new[] { Red, Fox, Red, Fox }];

    /// <summary>Adjacent phrase and an independent required term.</summary>
    private static readonly IReadOnlyList<IReadOnlyList<string>> Conjunction = [new[] { Red, Fox }, new[] { Blue }];

    /// <summary>Phrase with one omitted position between terms.</summary>
    private static readonly IReadOnlyList<IReadOnlyList<(string Text, int Position)>> Gap = [new[] { (Red, 0), (Fox, Two) }];

    /// <summary>Expected keys for the updated adjacent phrase.</summary>
    private static readonly object[] PhraseKeys = [1, Two, Five];

    /// <summary>Expected keys for the updated repeated phrase.</summary>
    private static readonly object[] RepeatedKeys = [Two];

    /// <summary>Expected keys for the updated conjunctive query.</summary>
    private static readonly object[] ConjunctionKeys = [1, Five];

    /// <summary>Expected key for the updated gap phrase.</summary>
    private static readonly object[] GapKeys = [1];

    /// <summary>Expected adjacent-phrase keys before the update.</summary>
    private static readonly object[] OldPhraseKeys = [1, Four];

    /// <summary>Expected gap-phrase key before the update.</summary>
    private static readonly object[] OldGapKeys = [Two];

    /// <summary>Updates repeated and gapped positions while matching fresh corpus hit counts and scores.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Apply_UpdatesPhraseFrequenciesAndPreservesOldSnapshot()
    {
        var original = new Bm25PostingIndex(
            [
                Doc(1, (Red, 0), (Fox, 1), (Red, Two), (Fox, Three)),
                Doc(Two, (Red, 0), (Fox, Two)),
                Doc(Three, (Blue, 0), (Fox, 1)),
                Doc(Four, (Red, 0), (Fox, 1), (Blue, Three)),
            ], CancellationToken.None);
        var first = Doc(1, (Red, 0), (Fox, Two), (Red, Three), (Fox, Four), (Blue, Five));
        var second = Doc(Two, (Red, 0), (Fox, 1), (Red, Two), (Fox, Three));
        var third = Doc(Three, (Blue, 0), (Fox, 1));
        var fifth = Doc(Five, (Red, Ten), (Fox, Eleven), (Blue, Twelve));
        var updated = original.Apply([1, Two, Four], [first, second, fifth], CancellationToken.None);
        var fresh = new Bm25PostingIndex([first, second, third, fifth], CancellationToken.None);
        await CheckAsync(
            updated.Search(Phrase, false, Saturation, Normalization, CancellationToken.None),
            fresh.Search(Phrase, false, Saturation, Normalization, CancellationToken.None),
            PhraseKeys);
        await CheckAsync(
            updated.Search(Repeated, false, Saturation, Normalization, CancellationToken.None),
            fresh.Search(Repeated, false, Saturation, Normalization, CancellationToken.None),
            RepeatedKeys);
        await CheckAsync(
            updated.Search(Conjunction, true, Saturation, Normalization, CancellationToken.None),
            fresh.Search(Conjunction, true, Saturation, Normalization, CancellationToken.None),
            ConjunctionKeys);
        await CheckAsync(
            updated.Search(Gap, false, Saturation, Normalization, CancellationToken.None),
            fresh.Search(Gap, false, Saturation, Normalization, CancellationToken.None),
            GapKeys);
        await CheckKeysAsync(original.Search(Phrase, false, Saturation, Normalization, CancellationToken.None), OldPhraseKeys);
        await CheckKeysAsync(original.Search(Gap, false, Saturation, Normalization, CancellationToken.None), OldGapKeys);
    }

    /// <summary>Checks result keys and exact ranked scores against a fresh build.</summary>
    /// <param name="actual">Incremental search result.</param>
    /// <param name="expected">Fresh search result.</param>
    /// <param name="keys">Expected matching keys.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(IReadOnlyList<KeyValuePair<object, double>> actual, IReadOnlyList<KeyValuePair<object, double>> expected, object[] keys)
    {
        await CheckKeysAsync(actual, keys);
        await Assert.That(actual.Count).IsEqualTo(expected.Count);
        for (var index = 0; index < actual.Count; index++)
        {
            await Assert.That(actual[index].Key).IsEqualTo(expected[index].Key);
            await Assert.That(actual[index].Value).IsEqualTo(expected[index].Value);
        }
    }

    /// <summary>Checks the matching keys regardless of rank.</summary>
    /// <param name="hits">Ranked search results.</param>
    /// <param name="expected">Expected matching keys.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckKeysAsync(IReadOnlyList<KeyValuePair<object, double>> hits, object[] expected)
    {
        List<object> keys = [];
        foreach (var hit in hits)
        {
            keys.Add(hit.Key);
        }

        await Assert.That(keys).IsEquivalentTo(expected);
    }

    /// <summary>Creates one document with explicit token positions.</summary>
    /// <param name="key">Document key.</param>
    /// <param name="tokens">Normalized terms and their original positions.</param>
    /// <returns>Positional document.</returns>
    private static KeyValuePair<object, IReadOnlyList<(string Text, int Position)>> Doc(int key, params (string Text, int Position)[] tokens) => new(key, tokens);
}
