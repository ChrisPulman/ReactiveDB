// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Boolean and positional BM25 search with Porter stemming and parsed stopwords together.</summary>
public sealed class FullTextAnalyzerExpressionTests
{
    /// <summary>Preserves phrase gaps and Boolean semantics after shared query and document analysis.</summary>
    /// <param name="expression">Expression parsed before indexed evaluation.</param>
    /// <param name="expected">Ordinally sorted matching document keys.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("RUNNING AND SENSORS", "a,z")]
    [Arguments("runs OR walking", "a,m,z")]
    [Arguments("runs AND NOT walking", "a,z")]
    [Arguments("NOT running", "m,q")]
    [Arguments("NOT NOT running", "a,z")]
    [Arguments("running AND walking", "")]
    [Arguments("\"run sensor\"", "a")]
    [Arguments("\"runs THE sensors\"", "z")]
    [Arguments("the", "")]
    [Arguments("NOT thé", "a,m,q,z")]
    [Arguments("(runs OR walking) AND NOT \"run the sensor\"", "a,m")]
    public async Task MatchesAnalyzedExpressions(string expression, string expected)
    {
        var index = Create();
        var query = FullTextQueryParser.Parse(expression, CancellationToken.None);
        var scores = index.Scores(query, 0, 0, CancellationToken.None);
        var keys = new List<string>();
        foreach (var pair in scores)
        {
            keys.Add((string)pair.Key);
            await Assert.That(double.IsFinite(pair.Value)).IsTrue();
            await Assert.That(pair.Value >= 0).IsTrue();
        }

        keys.Sort(StringComparer.Ordinal);
        await Assert.That(string.Join(",", keys)).IsEqualTo(expected);
    }

    /// <summary>Retains source order for equal stemmed BM25 scores rather than sorting document identifiers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RetainsSourceOrderAcrossEquivalentStemQueries()
    {
        var index = Create();
        foreach (var expression in new[] { "run", "RUNNING", "runs AND NOT walking" })
        {
            var query = FullTextQueryParser.Parse(expression, CancellationToken.None);
            var hits = index.Search(query, 0, 0, CancellationToken.None);
            const int expectedCount = 2;
            await Assert.That(hits.Count).IsEqualTo(expectedCount);
            await Assert.That(hits[0].Key).IsEqualTo("z");
            await Assert.That(hits[1].Key).IsEqualTo("a");
            await Assert.That(hits[0].Value).IsEqualTo(hits[1].Value);
        }
    }

    /// <summary>Creates an immutable index with deliberate source order and an all-stopword document.</summary>
    /// <returns>Configured expression index.</returns>
    private static FullTextExpressionIndex Create()
    {
        var tokenizer = new FullTextTokenizer(1, true, true, FullTextStopwords.Parse("Thé"), porter: true);
        return new(
            [new("z", "running the sensors"), new("a", "runs sensors"), new("m", "walking sensors"), new("q", "THE")],
            tokenizer,
            CancellationToken.None);
    }
}
