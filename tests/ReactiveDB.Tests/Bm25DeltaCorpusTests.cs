// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks persistent BM25 corpus updates and structural sharing.</summary>
public sealed class Bm25DeltaCorpusTests
{
    /// <summary>Unchanged document key.</summary>
    private const string Keep = "keep";

    /// <summary>Replaced document key.</summary>
    private const string Replace = "replace";

    /// <summary>Term that belongs only to the unchanged document.</summary>
    private const string Stable = "stable";

    /// <summary>Term shared between documents.</summary>
    private const string Shared = "shared";

    /// <summary>Repeated positional term.</summary>
    private const string Repeated = "repeated";

    /// <summary>Term removed from the corpus.</summary>
    private const string Obsolete = "obsolete";

    /// <summary>Second small position.</summary>
    private const int Two = 2;

    /// <summary>Third small position.</summary>
    private const int Three = 3;

    /// <summary>Fourth small position.</summary>
    private const int Four = 4;

    /// <summary>New position of the replaced document.</summary>
    private const int Seven = 7;

    /// <summary>Updates only affected term maps and preserves prior snapshots and document ordinals.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReplacementSharesUnchangedDocumentsAndPostings()
    {
        var original = Bm25Corpus.Empty.Apply(
            [],
            [Document(Keep, (Stable, 0), (Shared, 1), (Repeated, Three), (Repeated, Three), (Repeated, Four)),
             Document(Replace, (Shared, Two), (Obsolete, 0))],
            CancellationToken.None);
        var keepOrdinal = original.Ordinals[Keep];
        var replaceOrdinal = original.Ordinals[Replace];
        var updated = original.Apply(
            [Replace],
            [Document(Replace, (Shared, Seven), ("newterm", Two))],
            CancellationToken.None);

        await Assert.That(updated.Ordinals[Keep]).IsEqualTo(keepOrdinal);
        await Assert.That(updated.Ordinals[Replace]).IsEqualTo(replaceOrdinal);
        await Assert.That(updated.Documents[keepOrdinal]).IsSameReferenceAs(original.Documents[keepOrdinal]);
        await Assert.That(updated.Documents[replaceOrdinal]).IsNotSameReferenceAs(original.Documents[replaceOrdinal]);
        await Assert.That(updated.Postings[Stable]).IsSameReferenceAs(original.Postings[Stable]);
        await Assert.That(updated.Postings[Shared]).IsNotSameReferenceAs(original.Postings[Shared]);
        await Assert.That(updated.Postings[Shared][keepOrdinal]).IsSameReferenceAs(original.Postings[Shared][keepOrdinal]);
        await Assert.That(updated.Postings[Shared][replaceOrdinal].SetEquals([Seven])).IsTrue();
        await Assert.That(original.Postings[Shared][replaceOrdinal].SetEquals([Two])).IsTrue();
        await Assert.That(original.Postings.ContainsKey(Obsolete)).IsTrue();
        await Assert.That(updated.Postings.ContainsKey(Obsolete)).IsFalse();
        await Assert.That(updated.Postings.ContainsKey("newterm")).IsTrue();
        const long totalLength = 7;
        await Assert.That(original.Length).IsEqualTo(totalLength);
        await Assert.That(updated.Length).IsEqualTo(totalLength);
    }

    /// <summary>Duplicate token positions remain one posting while document length counts every token.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RepeatedPositionCountsTokensAndDeduplicatesPosting()
    {
        var corpus = Bm25Corpus.Empty.Apply(
            [],
            [Document(Keep, (Repeated, Three), (Repeated, Three), (Repeated, Four))],
            CancellationToken.None);
        var ordinal = corpus.Ordinals[Keep];
        await Assert.That(corpus.Documents[ordinal].Length).IsEqualTo(Three);
        await Assert.That(corpus.Length).IsEqualTo((long)Three);
        await Assert.That(corpus.Documents[ordinal].Terms[Repeated].SetEquals([Three, Four])).IsTrue();
        await Assert.That(corpus.Postings[Repeated][ordinal].SetEquals([Three, Four])).IsTrue();
        await Assert.That(corpus.Postings[Repeated][ordinal].Count).IsEqualTo(Two);
    }

    /// <summary>Removing a missing key leaves every existing document and term map unchanged.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RemovingMissingKeyKeepsCorpus()
    {
        var corpus = Bm25Corpus.Empty.Apply([], [Document(Keep, (Stable, 0), (Shared, 1))], CancellationToken.None);
        var unchanged = corpus.Apply(["missing"], [], CancellationToken.None);
        var ordinal = corpus.Ordinals[Keep];
        await Assert.That(unchanged.Documents.Count).IsEqualTo(1);
        await Assert.That(unchanged.Ordinals[Keep]).IsEqualTo(ordinal);
        await Assert.That(unchanged.Documents[ordinal]).IsSameReferenceAs(corpus.Documents[ordinal]);
        await Assert.That(unchanged.Postings[Stable]).IsSameReferenceAs(corpus.Postings[Stable]);
        await Assert.That(unchanged.Postings[Shared]).IsSameReferenceAs(corpus.Postings[Shared]);
        await Assert.That(unchanged.Length).IsEqualTo((long)Two);
    }

    /// <summary>Pairs a document key with positional tokens.</summary>
    /// <param name="key">Document key.</param>
    /// <param name="tokens">Token texts and positions.</param>
    /// <returns>The corpus input record.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static KeyValuePair<object, IReadOnlyList<(string Text, int Position)>> Document(string key, params (string Text, int Position)[] tokens) => new(key, tokens);
}
