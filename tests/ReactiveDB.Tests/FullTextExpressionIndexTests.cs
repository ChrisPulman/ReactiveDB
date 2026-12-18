// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed Boolean matching and positional phrase analysis.</summary>
public sealed class FullTextExpressionIndexTests
{
    /// <summary>Second document key and doubling factor.</summary>
    private const int Second = 2;

    /// <summary>Third document key.</summary>
    private const int Third = 3;

    /// <summary>Fourth document key.</summary>
    private const int Fourth = 4;

    /// <summary>Normalized cat term.</summary>
    private const string Cat = "cat";

    /// <summary>Normalized dog term.</summary>
    private const string Dog = "dog";

    /// <summary>Adjacent terms.</summary>
    private const string CatDog = "cat dog";

    /// <summary>Literal expression kind.</summary>
    private const string LiteralKind = "Literal";

    /// <summary>Malformed trees rejected by evaluation.</summary>
    private static readonly FullTextQueryNode[] InvalidNodes =
    [
        new("unknown", string.Empty, null, null),
        new("unknown", string.Empty, new(LiteralKind, Cat, null, null), null),
        new("AND", string.Empty, null, null),
        new("AND", string.Empty, new(LiteralKind, Cat, null, null), null)
    ];

    /// <summary>Checks matching, complement universe and score ties.</summary>
    /// <param name="query">Search expression.</param>
    /// <param name="expected">Source-order matching keys.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(Cat, "1,2")]
    [Arguments("cat AND dog", "1")]
    [Arguments("cat OR dog", "1,2,3")]
    [Arguments("NOT cat", "3,4")]
    [Arguments("NOT NOT cat", "1,2")]
    [Arguments("cat AND NOT dog", "2")]
    [Arguments("\"cat dog\"", "1")]
    [Arguments("\"cat the dog\"", "")]
    [Arguments("missing", "")]
    [Arguments("the", "")]
    [Arguments("NOT the", "1,2,3,4")]
    public async Task Matches(string query, string expected)
    {
        var index = Create();
        var hits = index.Search(FullTextQueryParser.Parse(query, CancellationToken.None), 0, 0, CancellationToken.None);
        await Assert.That(Keys(hits, true)).IsEqualTo(expected);
        foreach (var hit in hits)
        {
            await Assert.That(hit.Value >= 0).IsTrue();
        }
    }

    /// <summary>Checks score accumulation, stable ties and empty corpora.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Scores()
    {
        var tokenizer = new FullTextTokenizer(1, true, true, []);
        var index = new FullTextExpressionIndex([new(1, Cat), new(Second, Cat), new(Third, string.Empty)], tokenizer, CancellationToken.None);
        var term = FullTextQueryParser.Parse(Cat, CancellationToken.None);
        var hits = index.Search(term, 0, 0, CancellationToken.None);
        await Assert.That(Keys(hits, false)).IsEqualTo("1,2");
        var combined = index.Search(FullTextQueryParser.Parse("cat OR cat", CancellationToken.None), 0, 0, CancellationToken.None);
        await Assert.That(combined[0].Value).IsEqualTo(hits[0].Value * Second);
        var unequal = new FullTextExpressionIndex([new(1, CatDog), new(Second, Cat), new(Third, Cat)], tokenizer, CancellationToken.None);
        await Assert.That(Keys(unequal.Search(term, 1, 1, CancellationToken.None), false)).IsEqualTo("2,3,1");
        var empty = new FullTextExpressionIndex([], tokenizer, CancellationToken.None);
        await Assert.That(empty.Search(term, 0, 0, CancellationToken.None).Count).IsEqualTo(0);
    }

    /// <summary>Checks Unicode normalization and stopword position gaps.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Phrases()
    {
        var index = new FullTextExpressionIndex([new(1, "CAFÉ the dog"), new(Second, "cafe dog"), new(Third, "cafe quick dog")], new(1, true, true, ["the"]), CancellationToken.None);
        var adjacent = index.Search(FullTextQueryParser.Parse("\"cafe dog\"", CancellationToken.None), 0, 0, CancellationToken.None);
        await Assert.That(Keys(adjacent, false)).IsEqualTo("2");
        var gap = index.Search(FullTextQueryParser.Parse("\"cafe the dog\"", CancellationToken.None), 0, 0, CancellationToken.None);
        await Assert.That(Keys(gap, false)).IsEqualTo("1,3");
    }

    /// <summary>Checks invalid input and malformed trees.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        var index = Create();
        foreach (var node in InvalidNodes)
        {
            await Assert.That(() => index.Search(node, 0, 0, CancellationToken.None)).Throws<ArgumentException>();
        }

        await Assert.That(() => index.Search(null!, 0, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Search(new(LiteralKind, null!, null, null), 0, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Search(new(LiteralKind, Cat, null, null), -1, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.Search(new(LiteralKind, Cat, null, null), 0, 0, new(true))).Throws<OperationCanceledException>();
        var tokenizer = new FullTextTokenizer(1, true, true, []);
        await Assert.That(() => new FullTextExpressionIndex(null!, tokenizer, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => new FullTextExpressionIndex([], null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => new FullTextExpressionIndex([], tokenizer, new(true))).Throws<OperationCanceledException>();
        await Assert.That(() => new FullTextExpressionIndex([new(1, null!)], tokenizer, CancellationToken.None)).Throws<ArgumentNullException>();
    }

    /// <summary>Creates a small corpus including an empty document.</summary>
    /// <returns>Immutable expression index.</returns>
    private static FullTextExpressionIndex Create() => new([new(1, CatDog), new(Second, Cat), new(Third, Dog), new(Fourth, string.Empty)], new(1, true, true, ["the"]), CancellationToken.None);

    /// <summary>Formats matching keys, optionally sorted by key.</summary>
    /// <param name="hits">Search hits.</param>
    /// <param name="sort">Whether to sort document keys.</param>
    /// <returns>Comma separated keys.</returns>
    private static string Keys(IReadOnlyList<KeyValuePair<object, double>> hits, bool sort)
    {
        var keys = new List<int>();
        foreach (var hit in hits)
        {
            keys.Add((int)hit.Key);
        }

        if (sort)
        {
            keys.Sort();
        }

        return string.Join(',', keys);
    }
}
