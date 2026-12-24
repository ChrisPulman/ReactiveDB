// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks analyzer normalization, stemming and source token locations.</summary>
public sealed class FullTextAnalyzerTokenizerTests
{
    /// <summary>Stemming sees normalized terms while offsets and lengths refer to the original text.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NormalizationPrecedesStemmingAndPreservesLocations()
    {
        const int wordCount = 4;
        const int secondOffset = 6;
        const int secondLength = 7;
        const int thirdIndex = 2;
        const int thirdOffset = 14;
        const int thirdLength = 6;
        const int fourthIndex = 3;
        const int fourthOffset = 21;
        const int privateLength = 5;
        var tokenizer = new FullTextTokenizer(FullTextTokenizer.CurrentVersion, true, true, [], porter: true);
        var tokens = tokenizer.Tokenize("CÁRES running CAFE\u0301S \ue000cats", CancellationToken.None);

        await Assert.That(tokens.Count).IsEqualTo(wordCount);
        await Assert.That(tokens[0]).IsEqualTo(new("care", 0, privateLength, 0));
        await Assert.That(tokens[1]).IsEqualTo(new("run", secondOffset, secondLength, 1));
        await Assert.That(tokens[thirdIndex]).IsEqualTo(new("cafe", thirdOffset, thirdLength, thirdIndex));
        await Assert.That(tokens[fourthIndex]).IsEqualTo(new("\ue000cats", fourthOffset, privateLength, fourthIndex));
    }

    /// <summary>Stopwords use the same normalization and stemming as document tokens.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task StopwordsAreNormalizedAndStemmedBeforeMatching()
    {
        const int expectedCount = 2;
        const int firstLength = 6;
        const int finalOffset = 18;
        const int finalLength = 8;
        const int finalPosition = 3;
        var tokenizer = new FullTextTokenizer(FullTextTokenizer.CurrentVersion, true, true, ["RÚNNING", "CAFÉS", "running"], porter: true);
        var tokens = tokenizer.Tokenize("runner RUNS cafés skipping", CancellationToken.None);

        await Assert.That(tokens.Count).IsEqualTo(expectedCount);
        await Assert.That(tokens[0]).IsEqualTo(new("runner", 0, firstLength, 0));
        await Assert.That(tokens[1]).IsEqualTo(new("skip", finalOffset, finalLength, finalPosition));
    }

    /// <summary>Only lowercase ASCII terms are eligible when case or accent folding is disabled.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DisabledFoldingLeavesIneligibleTermsUnstemmed()
    {
        const int thirdIndex = 2;
        const int fourthIndex = 3;
        var caseSensitive = new FullTextTokenizer(FullTextTokenizer.CurrentVersion, false, true, [], porter: true);
        var terms = caseSensitive.Tokenize("RUNNING Running running RÚNNING", CancellationToken.None);
        await Assert.That(terms[0].Text).IsEqualTo("RUNNING");
        await Assert.That(terms[1].Text).IsEqualTo("Running");
        await Assert.That(terms[thirdIndex].Text).IsEqualTo("run");
        await Assert.That(terms[fourthIndex].Text).IsEqualTo("RUNNING");

        var accentSensitive = new FullTextTokenizer(FullTextTokenizer.CurrentVersion, true, false, [], porter: true);
        var accented = accentSensitive.Tokenize("CAFÉS cafés running", CancellationToken.None);
        await Assert.That(accented[0].Text).IsEqualTo("cafés");
        await Assert.That(accented[1].Text).IsEqualTo("cafés");
        await Assert.That(accented[thirdIndex].Text).IsEqualTo("run");
    }

    /// <summary>Cancellation is observed before processing either empty or nonempty text.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CancelledAnalysisStopsBeforeTokenization()
    {
        var tokenizer = new FullTextTokenizer(FullTextTokenizer.CurrentVersion, true, true, ["running"], porter: true);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.That(() => tokenizer.Tokenize(string.Empty, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => tokenizer.Tokenize("running cats", cancellation.Token)).Throws<OperationCanceledException>();
    }
}
