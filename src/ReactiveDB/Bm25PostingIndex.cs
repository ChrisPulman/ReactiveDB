// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Immutable positional posting snapshot with positive BM25 relevance scores.</summary>
internal sealed class Bm25PostingIndex
{
    /// <summary>Number of sorted runs combined by each merge.</summary>
    private const int MergeFanIn = 2;

    /// <summary>Document keys in stable source order.</summary>
    private readonly object[] _keys;

    /// <summary>Document token counts.</summary>
    private readonly int[] _lengths;

    /// <summary>Token positions indexed by term and document ordinal.</summary>
    private readonly Dictionary<string, Dictionary<int, HashSet<int>>> _postings = [];

    /// <summary>Initializes a new instance of the <see cref="Bm25PostingIndex"/> class.</summary>
    /// <param name="documents">Normalized contiguous document tokens.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    internal Bm25PostingIndex(IEnumerable<KeyValuePair<object, IReadOnlyList<string>>> documents, CancellationToken cancellationToken)
        : this(ConvertDocuments(documents), cancellationToken)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Bm25PostingIndex"/> class.</summary>
    /// <param name="documents">Unique keys and ordered normalized tokens.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <exception cref="ArgumentException">Keys must be unique.</exception>
    internal Bm25PostingIndex(IEnumerable<KeyValuePair<object, IReadOnlyList<(string Text, int Position)>>> documents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(documents);
        var keys = new List<object>();
        var lengths = new List<int>();
        var unique = new HashSet<object>();
        foreach (var document in documents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(document.Key);
            ArgumentNullException.ThrowIfNull(document.Value);
            if (!unique.Add(document.Key))
            {
                throw new ArgumentException("Document keys must be unique.", nameof(documents));
            }

            var ordinal = keys.Count;
            keys.Add(document.Key);
            lengths.Add(document.Value.Count);
            for (var position = 0; position < document.Value.Count; position++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var term = document.Value[position].Text;
                ArgumentException.ThrowIfNullOrEmpty(term);
                ref var posting = ref CollectionsMarshal.GetValueRefOrAddDefault(_postings, term, out _);
                posting ??= [];
                ref var positions = ref CollectionsMarshal.GetValueRefOrAddDefault(posting, ordinal, out _);
                positions ??= [];
                _ = positions.Add(document.Value[position].Position);
            }
        }

        _keys = keys.ToArray();
        _lengths = lengths.ToArray();
    }

    /// <summary>Gets the document keys in source order without copying the snapshot.</summary>
    internal ReadOnlySpan<object> Keys => _keys;

    /// <summary>Gets the corpus document count, including empty documents.</summary>
    internal int DocumentCount => _keys.Length;

    /// <summary>Gets average token count, including empty documents.</summary>
    internal double AverageLength => _lengths.Length == 0 ? 0 : _lengths.Average();

    /// <summary>Searches contiguous normalized phrases.</summary>
    /// <param name="phrases">Phrase tokens.</param>
    /// <param name="conjunctive">Whether all phrases must match.</param>
    /// <param name="k1">Saturation.</param>
    /// <param name="b">Length normalization.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Ranked results.</returns>
    internal IReadOnlyList<KeyValuePair<object, double>> Search(IReadOnlyList<IReadOnlyList<string>> phrases, bool conjunctive, double k1, double b, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(phrases);
        var converted = new List<IReadOnlyList<(string Text, int Position)>>(phrases.Count);
        foreach (var phrase in phrases)
        {
            converted.Add(ConvertTokens(phrase));
        }

        return Search(converted, conjunctive, k1, b, cancellationToken);
    }

    /// <summary>Searches normalized phrases and returns descending scores with stable source ties.</summary>
    /// <param name="phrases">Nonempty token sequences; singleton sequences represent terms.</param>
    /// <param name="conjunctive">Whether every phrase is required.</param>
    /// <param name="k1">Finite nonnegative saturation parameter.</param>
    /// <param name="b">Finite length normalization parameter between zero and one.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Ranked document keys and positive scores.</returns>
    /// <exception cref="ArgumentException">Phrases cannot be empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Parameters must be finite and within range.</exception>
    internal IReadOnlyList<KeyValuePair<object, double>> Search(
        IReadOnlyList<IReadOnlyList<(string Text, int Position)>> phrases,
        bool conjunctive,
        double k1,
        double b,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(phrases);
        ArgumentOutOfRangeException.ThrowIfNegative(k1);
        if (!double.IsFinite(k1))
        {
            throw new ArgumentOutOfRangeException(nameof(k1));
        }

        if (!double.IsFinite(b) || b < 0 || b > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(b));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var frequencies = new List<Dictionary<int, int>>(phrases.Count);
        foreach (var phrase in phrases)
        {
            ArgumentNullException.ThrowIfNull(phrase);
            if (phrase.Count == 0)
            {
                throw new ArgumentException("Phrases must contain tokens.", nameof(phrases));
            }

            foreach (var token in phrase)
            {
                ArgumentException.ThrowIfNullOrEmpty(token.Text);
            }

            var hits = FindPhrase(phrase, cancellationToken);
            frequencies.Add(hits);
        }

        return Rank(frequencies, conjunctive, k1, b, cancellationToken);
    }

    /// <summary>Converts documents to explicit positions.</summary>
    /// <param name="documents">Documents.</param>
    /// <returns>Positional documents.</returns>
    private static List<KeyValuePair<object, IReadOnlyList<(string Text, int Position)>>> ConvertDocuments(IEnumerable<KeyValuePair<object, IReadOnlyList<string>>> documents)
    {
        ArgumentNullException.ThrowIfNull(documents);
        List<KeyValuePair<object, IReadOnlyList<(string Text, int Position)>>> converted = [];
        foreach (var document in documents)
        {
            converted.Add(new(document.Key, ConvertTokens(document.Value)));
        }

        return converted;
    }

    /// <summary>Assigns contiguous positions.</summary>
    /// <param name="tokens">Tokens.</param>
    /// <returns>Positional tokens.</returns>
    private static List<(string Text, int Position)> ConvertTokens(IReadOnlyList<string> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var converted = new List<(string Text, int Position)>(tokens.Count);
        for (var position = 0; position < tokens.Count; position++)
        {
            converted.Add((tokens[position], position));
        }

        return converted;
    }

    /// <summary>Orders results stably without changing equal-score source order.</summary>
    /// <param name="results">Results in source order.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The computed result.</returns>
    private static List<KeyValuePair<object, double>> StableRank(List<KeyValuePair<object, double>> results, CancellationToken cancellationToken)
    {
        var hits = CollectionsMarshal.AsSpan(results);
        for (var index = 1; index < hits.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (hits[index - 1].Value >= hits[index].Value)
            {
                continue;
            }

            var pool = System.Buffers.ArrayPool<KeyValuePair<object, double>>.Shared;
            var buffer = pool.Rent(hits.Length / MergeFanIn);
            try
            {
                MergeRank(hits, buffer, cancellationToken);
            }
            finally
            {
                pool.Return(buffer, clearArray: true);
            }

            break;
        }

        return results;
    }

    /// <summary>Stably merges descending runs using scratch space for only the left half.</summary>
    /// <param name="hits">Contiguous source-ordered hits.</param>
    /// <param name="scratch">Reusable merge storage.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    private static void MergeRank(Span<KeyValuePair<object, double>> hits, Span<KeyValuePair<object, double>> scratch, CancellationToken cancellationToken)
    {
        if (hits.Length <= 1)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var middle = hits.Length / MergeFanIn;
        MergeRank(hits[..middle], scratch, cancellationToken);
        MergeRank(hits[middle..], scratch, cancellationToken);
        if (hits[middle - 1].Value >= hits[middle].Value)
        {
            return;
        }

        hits[..middle].CopyTo(scratch);
        var left = 0;
        var right = middle;
        var output = 0;
        while (left < middle && right < hits.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (scratch[left].Value >= hits[right].Value)
            {
                hits[output] = scratch[left];
                left++;
            }
            else
            {
                hits[output] = hits[right];
                right++;
            }

            output++;
        }

        scratch[left..middle].CopyTo(hits[output..]);
    }

    /// <summary>Scores matching document ordinals.</summary>
    /// <param name="frequencies">The frequencies value.</param>
    /// <param name="conjunctive">The conjunctive value.</param>
    /// <param name="k1">The k1 value.</param>
    /// <param name="b">The b value.</param>
    /// <param name="cancellationToken">The cancellationToken value.</param>
    /// <returns>The computed result.</returns>
    private List<KeyValuePair<object, double>> Rank(List<Dictionary<int, int>> frequencies, bool conjunctive, double k1, double b, CancellationToken cancellationToken)
    {
        var results = new List<KeyValuePair<object, double>>();
        var average = AverageLength;
        for (var ordinal = 0; ordinal < _keys.Length; ordinal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var matched = 0;
            var score = 0.0;
            foreach (var hits in frequencies)
            {
                if (!hits.TryGetValue(ordinal, out var frequency))
                {
                    continue;
                }

                matched++;
                const double smoothing = 0.5;
                var idf = Math.Log10(1 + ((_keys.Length - hits.Count + smoothing) / (hits.Count + smoothing)));
                score += idf * frequency * (k1 + 1) / (frequency + (k1 * (1 - b + (b * _lengths[ordinal] / average))));
            }

            if (matched > 0 && (!conjunctive || matched == frequencies.Count))
            {
                results.Add(new(_keys[ordinal], score));
            }
        }

        return StableRank(results, cancellationToken);
    }

    /// <summary>Finds positional phrase frequencies.</summary>
    /// <param name="phrase">The phrase value.</param>
    /// <param name="cancellationToken">The cancellationToken value.</param>
    /// <returns>The computed result.</returns>
    private Dictionary<int, int> FindPhrase(IReadOnlyList<(string Text, int Position)> phrase, CancellationToken cancellationToken)
    {
        Dictionary<int, int> hits = [];
        if (!_postings.TryGetValue(phrase[0].Text, out var starts))
        {
            return hits;
        }

        foreach (var document in starts)
        {
            foreach (var start in document.Value)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Matches(phrase, document.Key, start))
                {
                    continue;
                }

                ref var frequency = ref CollectionsMarshal.GetValueRefOrAddDefault(hits, document.Key, out _);
                frequency++;
            }
        }

        return hits;
    }

    /// <summary>Checks adjacent positions for a phrase.</summary>
    /// <param name="phrase">The phrase value.</param>
    /// <param name="document">The document value.</param>
    /// <param name="start">The start value.</param>
    /// <returns>The computed result.</returns>
    private bool Matches(IReadOnlyList<(string Text, int Position)> phrase, int document, int start)
    {
        for (var offset = 1; offset < phrase.Count; offset++)
        {
            if (!_postings.TryGetValue(phrase[offset].Text, out var posting)
                || !posting.TryGetValue(document, out var positions)
                || !positions.Contains(start + phrase[offset].Position - phrase[0].Position))
            {
                return false;
            }
        }

        return true;
    }
}
