// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies shared full-text tokenization.</summary>
public sealed class FullTextTokenizerTests
{
    /// <summary>Checks normalization, offsets, stopwords, punctuation and positions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Tokens()
    {
        const int Pair = 2;
        const int Third = 3;
        const int Fourth = 4;
        const int CombiningOffset = 10;
        const int SupplementaryOffset = 16;
        const int DigitOffset = 19;
        var tokenizer = new FullTextTokenizer(1, true, true, ["THE"]);
        var tokens = tokenizer.Tokenize("THE Café, e\u0301! 😀𐐀 42", CancellationToken.None);
        await Assert.That(tokens.Count).IsEqualTo(Fourth);
        await Assert.That(tokens[0]).IsEqualTo(new("cafe", Fourth, Fourth, 1));
        await Assert.That(tokens[1]).IsEqualTo(new("e", CombiningOffset, Pair, Pair));
        await Assert.That(tokens[Pair]).IsEqualTo(new("𐐨", SupplementaryOffset, Pair, Third));
        await Assert.That(tokens[Third]).IsEqualTo(new("42", DigitOffset, Pair, Fourth));
        await Assert.That(tokenizer.Tokenize(string.Empty, CancellationToken.None).Count).IsEqualTo(0);
        await Assert.That(tokenizer.Tokenize("...\u0301", CancellationToken.None).Count).IsEqualTo(0);
        await Assert.That(tokenizer.Tokenize("a\u0903 b\u20dd \ue000", CancellationToken.None).Count).IsEqualTo(Third);
        var exact = new FullTextTokenizer(1, false, false, []);
        await Assert.That(exact.Tokenize("É", CancellationToken.None)[0].Text).IsEqualTo("É");
    }

    /// <summary>Rejects unsupported configuration, nulls and canceled work.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static () => new FullTextTokenizer(0, true, true, [])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new FullTextTokenizer(1, true, true, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new FullTextTokenizer(1, true, true, [null!])).Throws<ArgumentNullException>();
        var tokenizer = new FullTextTokenizer(1, true, true, []);
        await Assert.That(() => tokenizer.Tokenize(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => tokenizer.Tokenize(string.Empty, new(true))).Throws<OperationCanceledException>();
    }
}
