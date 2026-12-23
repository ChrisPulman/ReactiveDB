// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks incremental expression indexes retain analysis, exclusions and immutable snapshots.</summary>
public sealed class Bm25DeltaExpressionTests
{
    /// <summary>Removed document key.</summary>
    private const int Second = 2;

    /// <summary>Retained empty document key.</summary>
    private const int Third = 3;

    /// <summary>New document key.</summary>
    private const int Fourth = 4;

    /// <summary>Delta updates share case, Unicode and stopword normalization with queries.</summary>
    /// <param name="query">Boolean or phrase expression.</param>
    /// <param name="oldKeys">Original source-order hits.</param>
    /// <param name="newKeys">Updated source-order hits.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CAFÉ", "1", "1,4")]
    [Arguments("cafe AND NOT cat", "", "1,4")]
    [Arguments("NOT dog", "1,3", "3")]
    [Arguments("NOT THE", "1,2,3", "1,3,4")]
    [Arguments("THE", "", "")]
    [Arguments("\"cafe dog\"", "", "4")]
    public async Task UpdatedAnalysisAndExclusions(string query, string oldKeys, string newKeys)
    {
        var original = Create();
        var retained = original.Search(FullTextQueryParser.Parse(query, CancellationToken.None), 0, 0, CancellationToken.None);
        var updated = original.Apply([1, Second], [new(1, "CAFE\u0301 THE DOG"), new(Fourth, "café dog")], CancellationToken.None);
        await Assert.That(Keys(retained)).IsEqualTo(oldKeys);
        var hits = updated.Search(FullTextQueryParser.Parse(query, CancellationToken.None), 0, 0, CancellationToken.None);
        await Assert.That(Keys(hits)).IsEqualTo(newKeys);
        await Assert.That(Keys(original.Search(FullTextQueryParser.Parse(query, CancellationToken.None), 0, 0, CancellationToken.None))).IsEqualTo(oldKeys);
        await Assert.That(Keys(retained)).IsEqualTo(oldKeys);
    }

    /// <summary>Canceled updates do not change the original index or retained ranked hits.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledApplyRetainsOriginalSnapshot()
    {
        var original = Create();
        var query = FullTextQueryParser.Parse("cafe", CancellationToken.None);
        var retained = original.Search(query, 0, 0, CancellationToken.None);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(() => original.Apply([1], [new(Fourth, "replacement")], cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(Keys(original.Search(query, 0, 0, CancellationToken.None))).IsEqualTo("1");
        await Assert.That(Keys(retained)).IsEqualTo("1");
        await Assert.That(() => original.Search(query, 0, 0, cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Creates a corpus with an empty document and a normalized stopword.</summary>
    /// <returns>Immutable expression index.</returns>
    private static FullTextExpressionIndex Create() => new(
        [new(1, "CAFÉ the cat"), new(Second, "dog"), new(Third, string.Empty)],
        new FullTextTokenizer(1, true, true, ["ThÉ"]),
        CancellationToken.None);

    /// <summary>Reads ranked keys without reordering source-order ties.</summary>
    /// <param name="hits">Ranked snapshot.</param>
    /// <returns>Comma-separated keys.</returns>
    private static string Keys(IReadOnlyList<KeyValuePair<object, double>> hits)
    {
        var keys = new List<object>(hits.Count);
        foreach (var hit in hits)
        {
            keys.Add(hit.Key);
        }

        return string.Join(',', keys);
    }
}
