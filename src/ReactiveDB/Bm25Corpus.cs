// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>An immutable document and positional posting snapshot for BM25 search.</summary>
internal sealed class Bm25Corpus
{
    /// <summary>The next ordinal reserved for a new document.</summary>
    private readonly long _nextOrdinal;

    /// <summary>Initializes a new instance of the <see cref="Bm25Corpus"/> class.</summary>
    /// <param name="documents">Documents ordered by stable ordinal.</param>
    /// <param name="ordinals">Document keys mapped to ordinals.</param>
    /// <param name="postings">Term and document positions.</param>
    /// <param name="length">Total number of tokens.</param>
    /// <param name="nextOrdinal">Ordinal assigned to the next new document.</param>
    private Bm25Corpus(
        ImmutableSortedDictionary<long, Bm25Document> documents,
        ImmutableDictionary<object, long> ordinals,
        ImmutableDictionary<string, ImmutableDictionary<long, HashSet<int>>> postings,
        long length,
        long nextOrdinal)
    {
        Documents = documents;
        Ordinals = ordinals;
        Postings = postings;
        Length = length;
        _nextOrdinal = nextOrdinal;
    }

    /// <summary>Gets an empty corpus.</summary>
    internal static Bm25Corpus Empty { get; } = new(
        ImmutableSortedDictionary<long, Bm25Document>.Empty,
        ImmutableDictionary<object, long>.Empty,
        ImmutableDictionary.Create<string, ImmutableDictionary<long, HashSet<int>>>(StringComparer.Ordinal),
        0,
        0);

    /// <summary>Gets documents in stable ordinal order.</summary>
    internal ImmutableSortedDictionary<long, Bm25Document> Documents { get; }

    /// <summary>Gets document ordinals by key.</summary>
    internal ImmutableDictionary<object, long> Ordinals { get; }

    /// <summary>Gets positional postings by term and document ordinal.</summary>
    internal ImmutableDictionary<string, ImmutableDictionary<long, HashSet<int>>> Postings { get; }

    /// <summary>Gets the total token count.</summary>
    internal long Length { get; }

    /// <summary>Applies removals before additions to produce a new immutable corpus.</summary>
    /// <param name="removed">Document keys to remove, ignoring missing keys.</param>
    /// <param name="added">New or replacement documents in source order.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>The updated corpus.</returns>
    /// <exception cref="ArgumentNullException">An input sequence, key, or token list is null.</exception>
    /// <exception cref="ArgumentException">An added key collides or a token text is invalid.</exception>
    /// <exception cref="OverflowException">An ordinal or total token count exceeds its range.</exception>
    internal Bm25Corpus Apply(
        IEnumerable<object> removed,
        IEnumerable<KeyValuePair<object, IReadOnlyList<(string Text, int Position)>>> added,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(removed);
        ArgumentNullException.ThrowIfNull(added);
        token.ThrowIfCancellationRequested();
        var documents = Documents.ToBuilder();
        var ordinals = Ordinals.ToBuilder();
        var postings = Postings.ToBuilder();
        var released = new Dictionary<object, long>();
        var length = Length;
        var nextOrdinal = _nextOrdinal;
        foreach (var key in removed)
        {
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(key);
            if (!ordinals.TryGetValue(key, out var ordinal))
            {
                continue;
            }

            var document = documents[ordinal];
            RemovePostings(postings, document, ordinal, token);
            _ = released.TryAdd(key, ordinal);
            _ = ordinals.Remove(key);
            _ = documents.Remove(ordinal);
            length = checked(length - document.Length);
        }

        foreach (var item in added)
        {
            token.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(item.Key);
            ArgumentNullException.ThrowIfNull(item.Value);
            if (ordinals.ContainsKey(item.Key))
            {
                throw new ArgumentException("Document keys must be unique.", nameof(added));
            }

            var document = new Bm25Document(item.Key, item.Value, token);
            long ordinal;
            if (!released.TryGetValue(item.Key, out ordinal))
            {
                ordinal = nextOrdinal;
                nextOrdinal = checked(nextOrdinal + 1);
            }

            if (!Documents.IsEmpty)
            {
                AddPostings(postings, document, ordinal, token);
            }

            ordinals.Add(item.Key, ordinal);
            documents.Add(ordinal, document);
            length = checked(length + document.Length);
        }

        token.ThrowIfCancellationRequested();
        var snapshot = documents.ToImmutable();
        var positions = Documents.IsEmpty ? BuildPostings(snapshot, token) : postings.ToImmutable();
        return new(snapshot, ordinals.ToImmutable(), positions, length, nextOrdinal);
    }

    /// <summary>Freezes each posting list once when building a corpus from scratch.</summary>
    /// <param name="documents">Newly indexed documents.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Posting lists by normalized term.</returns>
    private static ImmutableDictionary<string, ImmutableDictionary<long, HashSet<int>>> BuildPostings(
        ImmutableSortedDictionary<long, Bm25Document> documents,
        CancellationToken token)
    {
        var builders = new Dictionary<string, ImmutableDictionary<long, HashSet<int>>.Builder>();
        foreach (var document in documents)
        {
            foreach (var term in document.Value.Terms)
            {
                token.ThrowIfCancellationRequested();
                ref var builder = ref CollectionsMarshal.GetValueRefOrAddDefault(builders, term.Key, out _);
                builder ??= ImmutableDictionary.CreateBuilder<long, HashSet<int>>();
                builder.Add(document.Key, term.Value);
            }
        }

        var result = ImmutableDictionary.CreateBuilder<string, ImmutableDictionary<long, HashSet<int>>>(StringComparer.Ordinal);
        foreach (var pair in builders)
        {
            token.ThrowIfCancellationRequested();
            result.Add(pair.Key, pair.Value.ToImmutable());
        }

        return result.ToImmutable();
    }

    /// <summary>Removes one document from each of its term posting lists.</summary>
    /// <param name="postings">Mutable index builder.</param>
    /// <param name="document">Document being removed.</param>
    /// <param name="ordinal">Document ordinal.</param>
    /// <param name="token">Cancellation signal.</param>
    private static void RemovePostings(
        ImmutableDictionary<string, ImmutableDictionary<long, HashSet<int>>>.Builder postings,
        Bm25Document document,
        long ordinal,
        CancellationToken token)
    {
        foreach (var term in document.Terms)
        {
            token.ThrowIfCancellationRequested();
            var remaining = postings[term.Key].Remove(ordinal);
            if (remaining.IsEmpty)
            {
                _ = postings.Remove(term.Key);
            }
            else
            {
                postings[term.Key] = remaining;
            }
        }
    }

    /// <summary>Adds one document's owned position sets to its term posting lists.</summary>
    /// <param name="postings">Mutable index builder.</param>
    /// <param name="document">New document.</param>
    /// <param name="ordinal">Document ordinal.</param>
    /// <param name="token">Cancellation signal.</param>
    private static void AddPostings(
        ImmutableDictionary<string, ImmutableDictionary<long, HashSet<int>>>.Builder postings,
        Bm25Document document,
        long ordinal,
        CancellationToken token)
    {
        foreach (var term in document.Terms)
        {
            token.ThrowIfCancellationRequested();
            if (!postings.TryGetValue(term.Key, out var existing))
            {
                existing = ImmutableDictionary<long, HashSet<int>>.Empty;
            }

            postings[term.Key] = existing.Add(ordinal, term.Value);
        }
    }
}
