// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks stopword parsing and Unicode word validation.</summary>
public sealed class FullTextAnalyzerStopwordTests
{
    /// <summary>Accepts letter, digit and private-use words with following combining marks.</summary>
    /// <param name="word">Candidate token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("abc")]
    [Arguments("Café")]
    [Arguments("42")]
    [Arguments("\u0665")]
    [Arguments("\U00010400")]
    [Arguments("\ue000")]
    [Arguments("\U000f0000")]
    [Arguments("a\u0301")]
    [Arguments("a\u0903")]
    [Arguments("a\u20dd")]
    [Arguments("1\u0301")]
    [Arguments("\ue000\u0301")]
    public async Task IsWordAcceptsValidTokens(string word)
    {
        await Assert.That(FullTextStopwords.IsWord(word)).IsTrue();
        var parsed = FullTextStopwords.Parse(word);
        await Assert.That(parsed.Length).IsEqualTo(1);
        await Assert.That(parsed[0]).IsEqualTo(word);
    }

    /// <summary>Rejects leading marks, punctuation, separators and invalid scalar sequences.</summary>
    /// <param name="word">Candidate token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("\u0301a")]
    [Arguments("\u0903a")]
    [Arguments("\u20dda")]
    [Arguments("a-b")]
    [Arguments("a_b")]
    [Arguments("a.b")]
    [Arguments("a,b")]
    [Arguments("a(b")]
    [Arguments("a'b")]
    [Arguments("a\"b")]
    [Arguments("a\u200db")]
    [Arguments("😀")]
    [Arguments("\ud800")]
    public async Task IsWordRejectsInvalidTokens(string word)
    {
        await Assert.That(FullTextStopwords.IsWord(word)).IsFalse();
        if (word.Length != 0)
        {
            await Assert.That(() => FullTextStopwords.Parse(word)).Throws<FormatException>();
        }
    }

    /// <summary>Splits on whitespace and preserves the supplied tokens and duplicates in order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParsePreservesOrderAndDuplicates()
    {
        string[] expected = ["Café", "a\u0301", "\ue000", "42", "Café", "none"];
        const string input = " \tCafé\u2003a\u0301\n\ue000 42 Café none  ";
        await Assert.That(FullTextStopwords.IsWord(input)).IsFalse();
        var words = FullTextStopwords.Parse(input);
        await Assert.That(words.Length).IsEqualTo(expected.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            await Assert.That(words[i]).IsEqualTo(expected[i]);
        }
    }

    /// <summary>Recognizes an empty list and the case-insensitive standalone none marker.</summary>
    /// <param name="text">Empty-list representation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" \t\n")]
    [Arguments("none")]
    [Arguments(" NoNe ")]
    public async Task EmptyListRepresentations(string text) =>
        await Assert.That(FullTextStopwords.Parse(text).Length).IsEqualTo(0);

    /// <summary>Rejects a null list rather than silently treating it as empty.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullListIsRejected()
    {
        await Assert.That(FullTextStopwords.IsWord(null!)).IsFalse();
        await Assert.That(static () => FullTextStopwords.Parse(null!)).Throws<ArgumentNullException>();
    }
}
