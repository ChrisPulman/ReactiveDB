// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks immutable positional ranking snapshots.</summary>
public sealed class Bm25PostingIndexTests
{
    /// <summary>Fixture value.</summary>
    private const double Tolerance = 0.000000001;

    /// <summary>Fixture value.</summary>
    private const double LengthFactor = 1.75;

    /// <summary>Fixture value.</summary>
    private const double DefaultB = 0.75;

    /// <summary>Fixture value.</summary>
    private const double Average = 2.0;

    /// <summary>Fixture value.</summary>
    private const double Numerator = 3.5;

    /// <summary>Fixture value.</summary>
    private const double WeightedFrequency = 4.4;

    /// <summary>Fixture value.</summary>
    private const double DefaultK = 1.2;

    /// <summary>Fixture value.</summary>
    private const double Denominator = 1.5;

    /// <summary>Fixture value.</summary>
    private const int Second = 2;

    /// <summary>Fixture value.</summary>
    private const int Third = 3;

    /// <summary>Fixture value.</summary>
    private const int Fourth = 4;

    /// <summary>Whale term.</summary>
    private const string Whale = "whale";

    /// <summary>Empty documents.</summary>
    private static readonly KeyValuePair<object, IReadOnlyList<string>>[] EmptyDocuments = [];

    /// <summary>Empty phrases.</summary>
    private static readonly IReadOnlyList<IReadOnlyList<string>> EmptyQuery = [];

    /// <summary>Checks article matching, score arithmetic, and positional phrase selection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Articles()
    {
        List<string> tokens = ["red", "fox", "red", "fox"];
        KeyValuePair<object, IReadOnlyList<string>>[] documents = [new(1, tokens), new(Second, ["blue", Whale]), new(Third, []), new(Fourth, ["fox", "red"])];
        var index = new Bm25PostingIndex(documents, CancellationToken.None);
        tokens.Clear();
        var results = index.Search([["red", "fox"]], false, DefaultK, DefaultB, CancellationToken.None);
        await Assert.That(index.DocumentCount).IsEqualTo(Fourth);
        await Assert.That(index.AverageLength).IsEqualTo(Average);
        await Assert.That(results.Count).IsEqualTo(1);
        await Assert.That(results[0].Key).IsEqualTo(1);
        var expected = Math.Log10(1 + (Numerator / Denominator)) * WeightedFrequency / (Second + (DefaultK * LengthFactor));
        await Assert.That(Math.Abs(results[0].Value - expected) < Tolerance).IsTrue();
        await Assert.That(index.Search([["fox"], [Whale]], true, DefaultK, DefaultB, CancellationToken.None).Count).IsEqualTo(0);
        await Assert.That(index.Search([["fox"], [Whale]], false, 0, 0, CancellationToken.None).Count).IsEqualTo(Third);
        await Assert.That(index.Search([["missing"]], false, DefaultK, DefaultB, CancellationToken.None).Count).IsEqualTo(0);
        await Assert.That(index.Search(EmptyQuery, false, DefaultK, DefaultB, CancellationToken.None).Count).IsEqualTo(0);
        await Assert.That(new Bm25PostingIndex(EmptyDocuments, CancellationToken.None).AverageLength).IsEqualTo(0.0);
    }

    /// <summary>Rejects invalid scoring settings, malformed input, and cancellation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Validation()
    {
        var index = new Bm25PostingIndex(EmptyDocuments, CancellationToken.None);
        await Assert.That(() => index.Search((IReadOnlyList<IReadOnlyList<string>>)null!, false, 1, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Search((IReadOnlyList<IReadOnlyList<string>>)[null!], false, 1, 0, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => new Bm25PostingIndex((IEnumerable<KeyValuePair<object, IReadOnlyList<string>>>)null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => new Bm25PostingIndex((IEnumerable<KeyValuePair<object, IReadOnlyList<string>>>)[new(null!, [])], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => new Bm25PostingIndex((IEnumerable<KeyValuePair<object, IReadOnlyList<string>>>)[new(1, null!)], CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(() => index.Search(EmptyQuery, false, -1, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.Search(EmptyQuery, false, double.PositiveInfinity, 0, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.Search(EmptyQuery, false, 1, double.NaN, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.Search(EmptyQuery, false, 1, -1, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.Search(EmptyQuery, false, 1, Second, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => index.Search((IReadOnlyList<IReadOnlyList<string>>)[[]], false, 1, 0, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => index.Search([[string.Empty]], false, 1, 0, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => index.Search(EmptyQuery, false, 1, 0, new(true))).Throws<OperationCanceledException>();
        KeyValuePair<object, IReadOnlyList<string>>[] duplicate = [new(1, []), new(1, [])];
        await Assert.That(() => new Bm25PostingIndex(duplicate, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(() => new Bm25PostingIndex(duplicate, new CancellationToken(true))).Throws<OperationCanceledException>();
        var tied = new Bm25PostingIndex((IEnumerable<KeyValuePair<object, IReadOnlyList<string>>>)[new(Second, ["a"]), new(1, ["a"])], CancellationToken.None);
        await Assert.That(tied.Search([["a"]], true, 1, 1, CancellationToken.None)[0].Key).IsEqualTo(Second);
    }

    /// <summary>Orders ascending source scores by relevance and preserves equal-score source ties.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task AscendingScores()
    {
        KeyValuePair<object, IReadOnlyList<string>>[] documents =
            [new(1, ["a", "b", "b", "b"]), new(Second, ["a", "b", "b"]), new(Third, ["a", "b"]), new(Fourth, ["a"])];
        var index = new Bm25PostingIndex(documents, CancellationToken.None);
        var results = index.Search([["a"]], false, DefaultK, DefaultB, CancellationToken.None);
        await Assert.That(results[1].Key).IsEqualTo(Third);
        await Assert.That(results[Second].Key).IsEqualTo(Second);
        await Assert.That(results[0].Key).IsEqualTo(Fourth);
        await Assert.That(results[Third].Key).IsEqualTo(1);
    }

    /// <summary>Retains source order for equal scores split across an odd-sized merge.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StableAcrossRuns()
    {
        KeyValuePair<object, IReadOnlyList<string>>[] documents =
            [new("first", ["a"]), new("middle", ["a", "b"]), new("second", ["a"]), new("long", ["a", "b", "b"]), new("third", ["a"])];
        var index = new Bm25PostingIndex(documents, CancellationToken.None);
        var results = index.Search([["a"]], false, DefaultK, DefaultB, CancellationToken.None);
        await Assert.That(results[0].Key).IsEqualTo("first");
        await Assert.That(results[1].Key).IsEqualTo("second");
        await Assert.That(results[Second].Key).IsEqualTo("third");
        await Assert.That(results[Third].Key).IsEqualTo("middle");
        await Assert.That(results[Fourth].Key).IsEqualTo("long");
    }
}
