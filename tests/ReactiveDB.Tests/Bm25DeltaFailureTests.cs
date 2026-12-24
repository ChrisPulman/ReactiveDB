// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Document = System.Collections.Generic.KeyValuePair<object, System.Collections.Generic.IReadOnlyList<(string Text, int Position)>>;

namespace ReactiveDB.Tests;

/// <summary>Checks failed incremental BM25 updates and immutable source snapshots.</summary>
public sealed class Bm25DeltaFailureTests
{
    /// <summary>Existing second document key.</summary>
    private const int Second = 2;

    /// <summary>First new document key.</summary>
    private const int Third = 3;

    /// <summary>Second new document key.</summary>
    private const int Fourth = 4;

    /// <summary>Expected original document count.</summary>
    private const int OriginalCount = 2;

    /// <summary>Expected original average token count.</summary>
    private const double OriginalAverage = 1.5;

    /// <summary>BM25 saturation parameter.</summary>
    private const double K1 = 1.2;

    /// <summary>BM25 length normalization parameter.</summary>
    private const double B = 0.75;

    /// <summary>Term in the first original document.</summary>
    private const string Red = "red";

    /// <summary>Term in the second original document.</summary>
    private const string Blue = "blue";

    /// <summary>Term introduced by a candidate update.</summary>
    private const string NewTerm = "new";

    /// <summary>Term in the second candidate addition.</summary>
    private const string OtherTerm = "other";

    /// <summary>Expected stable key ordering.</summary>
    private const string KeyOrder = "1,2";

    /// <summary>Rejects collisions and repeated additions without mutating the original snapshot.</summary>
    /// <param name="scenario">Duplicate or remaining-key collision scenario.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task DuplicateAdditionsAreAtomic(int scenario)
    {
        var index = CreateIndex();
        object[] removed = scenario switch { 1 => [1], Second => [Second], _ => [] };
        Document[] additions = scenario switch
        {
            1 => [new(1, [(NewTerm, 0)]), new(1, [(OtherTerm, 0)])],
            Third => [new(Third, [(NewTerm, 0)]), new(Third, [(OtherTerm, 0)])],
            _ => [new(1, [(NewTerm, 0)])],
        };
        await Assert.That(() => index.Apply(removed, additions, CancellationToken.None)).Throws<ArgumentException>();
        await CheckOriginalAsync(index);
    }

    /// <summary>Removing and re-adding one key is valid and still leaves the original snapshot intact.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacingRemovedKeyDoesNotMutateSource()
    {
        var index = CreateIndex();
        Document[] replacement = [new(1, [(NewTerm, 0)])];
        var updated = index.Apply([1], replacement, CancellationToken.None);
        await Assert.That(string.Join(",", updated.Keys)).IsEqualTo(KeyOrder);
        await Assert.That(updated.DocumentCount).IsEqualTo(OriginalCount);
        await Assert.That(Search(updated, Red).Count).IsEqualTo(0);
        await Assert.That(Search(updated, NewTerm)[0].Key).IsEqualTo(1);
        await CheckOriginalAsync(index);
    }

    /// <summary>Rejects null sequences, keys and token lists and invalid token text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidArgumentsAreAtomic()
    {
        var index = CreateIndex();
        await Assert.That(() => index.Apply(null!, [], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Apply([], null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Apply([null!], [], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Apply([], [new(null!, [("word", 0)])], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Apply([], [new(Third, null!)], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Apply([], [new(Third, [(null!, 0)])], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Apply([], [new(Third, [(string.Empty, 0)])], CancellationToken.None)).Throws<ArgumentException>();
        await CheckOriginalAsync(index);
    }

    /// <summary>Cancellation during either source enumeration leaves existing documents unchanged.</summary>
    /// <param name="adding">Whether cancellation occurs in additions instead of removals.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task CancellationDuringEnumerationIsAtomic(bool adding)
    {
        var index = CreateIndex();
        using var cancellation = new CancellationTokenSource();
        var removed = adding ? Array.Empty<object>() : CancelRemovals(cancellation);
        var added = adding ? CancelAdditions(cancellation) : Array.Empty<Document>();
        await Assert.That(() => index.Apply(removed, added, cancellation.Token)).Throws<OperationCanceledException>();
        await CheckOriginalAsync(index);
    }

    /// <summary>Creates a two-document positional index.</summary>
    /// <returns>Original snapshot.</returns>
    private static Bm25PostingIndex CreateIndex()
    {
        Document[] documents = [new(1, [(Red, 0), ("fox", 1)]), new(Second, [(Blue, 0)])];
        return new(documents, CancellationToken.None);
    }

    /// <summary>Checks source keys, lengths and term matches after an update attempt.</summary>
    /// <param name="index">Original index.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckOriginalAsync(Bm25PostingIndex index)
    {
        await Assert.That(index.DocumentCount).IsEqualTo(OriginalCount);
        await Assert.That(index.AverageLength).IsEqualTo(OriginalAverage);
        await Assert.That(string.Join(",", index.Keys)).IsEqualTo(KeyOrder);
        await Assert.That(Search(index, Red)[0].Key).IsEqualTo(1);
        await Assert.That(Search(index, Blue)[0].Key).IsEqualTo(Second);
        await Assert.That(Search(index, NewTerm).Count).IsEqualTo(0);
    }

    /// <summary>Searches a single term in an index.</summary>
    /// <param name="index">Index under test.</param>
    /// <param name="term">Normalized term.</param>
    /// <returns>Ranked hits.</returns>
    private static IReadOnlyList<KeyValuePair<object, double>> Search(Bm25PostingIndex index, string term)
    {
        IReadOnlyList<string>[] phrases = [[term]];
        return index.Search(phrases, false, K1, B, CancellationToken.None);
    }

    /// <summary>Requests cancellation after the first removal.</summary>
    /// <param name="source">Cancellation source.</param>
    /// <returns>Removal sequence.</returns>
    private static IEnumerable<object> CancelRemovals(CancellationTokenSource source)
    {
        yield return 1;
        source.Cancel();
        yield return Second;
    }

    /// <summary>Requests cancellation after the first addition.</summary>
    /// <param name="source">Cancellation source.</param>
    /// <returns>Addition sequence.</returns>
    private static IEnumerable<Document> CancelAdditions(CancellationTokenSource source)
    {
        yield return new(Third, [(NewTerm, 0)]);
        source.Cancel();
        yield return new(Fourth, [(OtherTerm, 0)]);
    }
}
