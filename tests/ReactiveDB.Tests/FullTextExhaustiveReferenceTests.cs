// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exhaustively compares Boolean index membership with truth tables.</summary>
public sealed class FullTextExhaustiveReferenceTests
{
    /// <summary>Number of membership combinations.</summary>
    private const int Combinations = 8;

    /// <summary>First alphabet word.</summary>
    private const string Alpha = "alpha";

    /// <summary>Second alphabet word.</summary>
    private const string Beta = "beta";

    /// <summary>Third term bit.</summary>
    private const int ThirdBit = 4;

    /// <summary>Second term bit.</summary>
    private const int SecondBit = 2;

    /// <summary>Checks every truth assignment against independent Boolean expressions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExhaustiveBooleanMembership()
    {
        var documents = BooleanDocuments();

        var index = new FullTextExpressionIndex(documents, new(1, true, true, []), CancellationToken.None);
        for (var mask = 0; mask < Combinations; mask++)
        {
            var cases = TruthCases(mask);
            foreach (var item in cases)
            {
                var hits = index.Search(FullTextQueryParser.Parse(item.Query, CancellationToken.None), 0, 0, CancellationToken.None);
                await Assert.That(Contains(hits, mask)).IsEqualTo(item.Expected);
            }
        }
    }

    /// <summary>Checks phrase frequency and rank by scanning every possible start directly.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExhaustivePhraseRanking()
    {
        const double saturation = 1.2;
        const double normalization = 0.75;
        const double smoothing = 0.5;
        const double tolerance = 0.000000001;
        var corpus = BinaryCorpus();

        var index = new FullTextExpressionIndex(Documents(corpus), new(1, true, true, ["the"]), CancellationToken.None);
        string[][] phrases = [[Alpha], [Beta], [Alpha, Alpha], [Alpha, Beta], [Beta, Alpha], [Beta, Beta]];
        var total = 0;
        foreach (var words in corpus)
        {
            total += words.Length;
        }

        var average = (double)total / corpus.Count;
        foreach (var phrase in phrases)
        {
            var frequencies = Frequencies(corpus, phrase);
            var containing = 0;
            foreach (var frequency in frequencies)
            {
                containing += frequency > 0 ? 1 : 0;
            }

            var expected = new List<KeyValuePair<object, double>>();
            for (var key = 0; key < corpus.Count; key++)
            {
                var frequency = frequencies[key];
                if (frequency == 0)
                {
                    continue;
                }

                var rarity = Math.Log10(1 + ((corpus.Count - containing + smoothing) / (containing + smoothing)));
                var lengthPenalty = saturation * (1 - normalization + (normalization * corpus[key].Length / average));
                expected.Add(new(key, rarity * (saturation + 1) / (1 + (lengthPenalty / frequency))));
            }

            var ranked = Rank(expected);
            var query = FullTextQueryParser.Parse($"\"{string.Join(' ', phrase)}\"", CancellationToken.None);
            var actual = index.Search(query, saturation, normalization, CancellationToken.None);
            await Assert.That(actual.Count).IsEqualTo(ranked.Length);
            for (var position = 0; position < ranked.Length; position++)
            {
                await Assert.That(actual[position].Key).IsEqualTo(ranked[position].Key);
                await Assert.That(Math.Abs(actual[position].Value - ranked[position].Value) < tolerance).IsTrue();
            }
        }
    }

    /// <summary>Checks the published two-document article fixture with explicit normalization.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ArticleAndPositionGaps()
    {
        const string first = "The mallard is a dabbling duck that breeds throughout the temperate.";
        const string second = "The cat is a domestic species of small carnivorous mammal.";
        const int third = 3;
        const int fourth = 4;
        const int fifth = 5;
        var index = new FullTextExpressionIndex(
            [new(0, first), new(1, second), new(SecondBit, "alpha the beta"), new(third, "alpha gamma beta"), new(fourth, "alpha beta"), new(fifth, string.Empty)],
            new(1, true, true, ["the"]),
            CancellationToken.None);
        (string Query, string Keys)[] cases =
        [
            ("mallard OR duck", "0"),
            ("cat AND small", "1"),
            ("\"alpha beta\"", "4"),
            ("\"alpha the beta\"", "2,3"),
            ("NOT (mallard OR cat OR alpha)", "5")
        ];
        foreach (var item in cases)
        {
            var hits = index.Search(FullTextQueryParser.Parse(item.Query, CancellationToken.None), 0, 0, CancellationToken.None);
            await Assert.That(Keys(hits)).IsEqualTo(item.Keys);
        }
    }

    /// <summary>Checks the chapter 19.7 acceptance fixture using the original fox query.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SpecificationArticleAcceptance()
    {
        var tokenizer = new FullTextTokenizer(1, true, true, []);
        var index = new FullTextExpressionIndex([new(1, "red fox"), new(SecondBit, "blue whale")], tokenizer, CancellationToken.None);
        var hits = index.Search(FullTextQueryParser.Parse("fox", CancellationToken.None), 0, 0, CancellationToken.None);
        await Assert.That(hits.Count).IsEqualTo(1);
        await Assert.That(hits[0].Key).IsEqualTo(1);
    }

    /// <summary>Builds all Boolean membership documents.</summary>
    /// <returns>Corpus.</returns>
    private static List<KeyValuePair<object, string>> BooleanDocuments()
    {
        var documents = new List<KeyValuePair<object, string>>();
        for (var mask = 0; mask < Combinations; mask++)
        {
            var words = new List<string>();
            if ((mask & 1) != 0)
            {
                words.Add("alpha alpha");
            }

            if ((mask & SecondBit) != 0)
            {
                words.Add(Beta);
            }

            if ((mask & ThirdBit) != 0)
            {
                words.Add("gamma");
            }

            documents.Add(new(mask, string.Join(' ', words)));
        }

        return documents;
    }

    /// <summary>Finds a key by direct traversal.</summary>
    /// <param name="hits">Ranked hits.</param>
    /// <param name="key">Expected key.</param>
    /// <returns>Whether present.</returns>
    private static bool Contains(IReadOnlyList<KeyValuePair<object, double>> hits, int key)
    {
        foreach (var hit in hits)
        {
            if ((int)hit.Key == key)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Generates one binary sequence.</summary>
    /// <param name="length">Sequence length.</param>
    /// <param name="mask">Binary assignment.</param>
    /// <returns>Words.</returns>
    private static string[] Words(int length, int mask)
    {
        var words = new string[length];
        for (var position = 0; position < length; position++)
        {
            words[position] = (mask & (1 << position)) == 0 ? Alpha : Beta;
        }

        return words;
    }

    /// <summary>Converts word sequences into indexed documents.</summary>
    /// <param name="corpus">Word sequences.</param>
    /// <returns>Documents.</returns>
    private static List<KeyValuePair<object, string>> Documents(List<string[]> corpus)
    {
        var documents = new List<KeyValuePair<object, string>>();
        for (var key = 0; key < corpus.Count; key++)
        {
            documents.Add(new(key, string.Join(' ', corpus[key])));
        }

        return documents;
    }

    /// <summary>Counts overlapping occurrences by direct scanning.</summary>
    /// <param name="corpus">Word sequences.</param>
    /// <param name="phrase">Words to find.</param>
    /// <returns>Per-document frequencies.</returns>
    private static int[] Frequencies(List<string[]> corpus, string[] phrase)
    {
        var counts = new int[corpus.Count];
        for (var key = 0; key < corpus.Count; key++)
        {
            var words = corpus[key];
            for (var start = 0; start <= words.Length - phrase.Length; start++)
            {
                if (words.AsSpan(start, phrase.Length).SequenceEqual(phrase))
                {
                    counts[key]++;
                }
            }
        }

        return counts;
    }

    /// <summary>Orders oracle scores preserving source ties.</summary>
    /// <param name="hits">Oracle scores.</param>
    /// <returns>Sorted array.</returns>
    private static KeyValuePair<object, double>[] Rank(List<KeyValuePair<object, double>> hits)
    {
        var result = hits.ToArray();
        for (var end = result.Length; end > 1; end--)
        {
            for (var position = 1; position < end; position++)
            {
                if (result[position - 1].Value < result[position].Value)
                {
                    (result[position - 1], result[position]) = (result[position], result[position - 1]);
                }
            }
        }

        return result;
    }

    /// <summary>Formats keys in numeric order.</summary>
    /// <param name="hits">Search results.</param>
    /// <returns>Comma separated keys.</returns>
    private static string Keys(IReadOnlyList<KeyValuePair<object, double>> hits)
    {
        var keys = new List<int>();
        foreach (var hit in hits)
        {
            keys.Add((int)hit.Key);
        }

        keys.Sort();
        return string.Join(',', keys);
    }

    /// <summary>Evaluates independent Boolean expressions.</summary>
    /// <param name="mask">Truth assignment.</param>
    /// <returns>Queries and expected truth values.</returns>
    private static (string Query, bool Expected)[] TruthCases(int mask)
    {
        var alpha = (mask & 1) != 0;
        var beta = (mask & SecondBit) != 0;
        var gamma = (mask & ThirdBit) != 0;
        return
        [
            ("(alpha OR beta) AND NOT gamma", (alpha || beta) && !gamma),
            ("NOT (alpha AND beta) OR gamma", !(alpha && beta) || gamma),
            ("alpha AND (beta OR NOT gamma)", alpha && (beta || !gamma)),
            ("NOT alpha AND NOT beta AND NOT gamma", !alpha && !beta && !gamma),
            ("alpha OR alpha", alpha),
            ("\"alpha alpha\"", alpha)
        ];
    }

    /// <summary>Enumerates all short binary word sequences.</summary>
    /// <returns>Corpus including empty document.</returns>
    private static List<string[]> BinaryCorpus()
    {
        const int maximumLength = 4;
        List<string[]> corpus = [[]];
        for (var length = 1; length <= maximumLength; length++)
        {
            for (var mask = 0; mask < (1 << length); mask++)
            {
                corpus.Add(Words(length, mask));
            }
        }

        return corpus;
    }
}
