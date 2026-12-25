// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Evaluates parsed Boolean search expressions against an immutable document index.</summary>
internal sealed class FullTextExpressionIndex
{
    /// <summary>Shared document and query analysis.</summary>
    private readonly FullTextTokenizer _tokenizer;

    /// <summary>Positional relevance index.</summary>
    private readonly Bm25PostingIndex _index;

    /// <summary>One complete field projection per immutable index version.</summary>
    private Tuple<string[], FullTextExpressionIndex>? _projection;

    /// <summary>Initializes a new instance of the <see cref="FullTextExpressionIndex"/> class.</summary>
    /// <param name="documents">Unique document keys and source text.</param>
    /// <param name="tokenizer">Shared analysis configuration.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    internal FullTextExpressionIndex(IEnumerable<KeyValuePair<object, string>> documents, FullTextTokenizer tokenizer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(tokenizer);
        cancellationToken.ThrowIfCancellationRequested();
        _tokenizer = tokenizer;
        _index = new(AnalyzeDocuments(documents, cancellationToken), cancellationToken);
    }

    /// <summary>Initializes a new instance of the <see cref="FullTextExpressionIndex"/> class from an updated posting index.</summary>
    /// <param name="tokenizer">Shared analysis configuration.</param>
    /// <param name="index">Updated positional index.</param>
    private FullTextExpressionIndex(FullTextTokenizer tokenizer, Bm25PostingIndex index)
    {
        _tokenizer = tokenizer;
        _index = index;
    }

    /// <summary>Reuses a matching field projection or publishes a fully built replacement.</summary>
    /// <param name="table">Source snapshot.</param>
    /// <param name="selection">Validated subset in index order.</param>
    /// <param name="token">Build cancellation.</param>
    /// <returns>Immutable index over only the selected text.</returns>
    internal FullTextExpressionIndex Project(SqlTable table, SqlFtsDefinition selection, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var cached = Volatile.Read(ref _projection);
        if (cached is not null && cached.Item1.AsSpan().SequenceEqual(selection.Fields))
        {
            return cached.Item2;
        }

        var index = selection.Build(table, token);
        Volatile.Write(ref _projection, Tuple.Create(selection.Fields, index));
        return index;
    }

    /// <summary>Creates a new index by analyzing only added or replaced document text.</summary>
    /// <param name="removed">Document keys to remove before additions.</param>
    /// <param name="added">New document keys and text in source order.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>A new index sharing the existing tokenizer and unchanged corpus data.</returns>
    /// <exception cref="ArgumentNullException">A collection, key or document text is null.</exception>
    /// <exception cref="ArgumentException">A document key is duplicated or collides with an existing document.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    internal FullTextExpressionIndex Apply(IEnumerable<object> removed, IEnumerable<KeyValuePair<object, string>> added, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(removed);
        ArgumentNullException.ThrowIfNull(added);
        token.ThrowIfCancellationRequested();
        var index = _index.Apply(removed, AnalyzeDocuments(added, token), token);
        return new(_tokenizer, index);
    }

    /// <summary>Matches the expression and orders scores descending with source-order ties.</summary>
    /// <param name="query">Parsed query.</param>
    /// <param name="k1">BM25 saturation parameter.</param>
    /// <param name="b">BM25 length normalization parameter.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Matching document keys with nonnegative relevance scores.</returns>
    internal IReadOnlyList<KeyValuePair<object, double>> Search(FullTextQueryNode query, double k1, double b, CancellationToken cancellationToken)
    {
        var matches = Scores(query, k1, b, cancellationToken);
        var result = new List<KeyValuePair<object, double>>(matches.Count);
        var ordered = true;
        var previous = double.PositiveInfinity;
        foreach (var key in _index.Keys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!matches.TryGetValue(key, out var score))
            {
                continue;
            }

            result.Add(new(key, score));
            ordered &= previous >= score;
            previous = score;
        }

        if (!ordered)
        {
            Rank(result, cancellationToken);
        }

        return result;
    }

    /// <summary>Provides key lookups without allocating and sorting a ranked output.</summary>
    /// <param name="query">Parsed search query.</param>
    /// <param name="k1">Term saturation.</param>
    /// <param name="b">Length normalization.</param>
    /// <param name="cancellationToken">Execution cancellation.</param>
    /// <returns>Statement-owned scores by document key.</returns>
    internal Dictionary<object, double> Scores(FullTextQueryNode query, double k1, double b, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        IReadOnlyList<IReadOnlyList<(string Text, int Position)>> empty = [];
        _ = _index.Search(empty, false, k1, b, cancellationToken);
        return Evaluate(query, k1, b, cancellationToken);
    }

    /// <summary>Ranks unordered hits using source ordinals to resolve ties.</summary>
    /// <param name="result">Source ordered hits, rewritten in relevance order.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    private static void Rank(List<KeyValuePair<object, double>> result, CancellationToken cancellationToken)
    {
        var queue = new PriorityQueue<object, (double Score, int Ordinal)>(result.Count);
        for (var ordinal = 0; ordinal < result.Count; ordinal++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var hit = result[ordinal];
            queue.Enqueue(hit.Key, (-hit.Value, ordinal));
        }

        var position = 0;
        while (queue.TryDequeue(out var key, out var priority))
        {
            cancellationToken.ThrowIfCancellationRequested();
            result[position] = new(key, -priority.Score);
            position++;
        }
    }

    /// <summary>Analyzes text while retaining original word positions.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Normalized positional terms.</returns>
    private (string Text, int Position)[] Analyze(string text, CancellationToken cancellationToken)
    {
        var tokens = _tokenizer.Tokenize(text, cancellationToken);
        var terms = new (string Text, int Position)[tokens.Count];
        for (var index = 0; index < tokens.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var token = tokens[index];
            terms[index] = (token.Text, token.Position);
        }

        return terms;
    }

    /// <summary>Evaluates one expression subtree.</summary>
    /// <param name="node">Subtree.</param>
    /// <param name="k1">Saturation parameter.</param>
    /// <param name="b">Length normalization parameter.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Matching keys and accumulated scores.</returns>
    /// <exception cref="ArgumentException">Expression structure is invalid.</exception>
    private Dictionary<object, double> Evaluate(FullTextQueryNode node, double k1, double b, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (node.Kind is "Literal" or "Phrase")
        {
            return MatchText(node.Text, k1, b, cancellationToken);
        }

        if (node.Left is null || node.Kind is not ("NOT" or "AND" or "OR"))
        {
            throw new ArgumentException("Invalid full-text expression.", nameof(node));
        }

        var left = Evaluate(node.Left, k1, b, cancellationToken);
        if (node.Kind == "NOT")
        {
            return Complement(left, cancellationToken);
        }

        if (node.Right is null)
        {
            throw new ArgumentException("Missing right search operand.", nameof(node));
        }

        var right = Evaluate(node.Right, k1, b, cancellationToken);
        return Combine(left, right, node.Kind == "AND", cancellationToken);
    }

    /// <summary>Combines positive subtree matches.</summary>
    /// <param name="left">Left matches.</param>
    /// <param name="right">Right matches.</param>
    /// <param name="conjunctive">Whether both operands are required.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Combined matches.</returns>
    private Dictionary<object, double> Combine(Dictionary<object, double> left, Dictionary<object, double> right, bool conjunctive, CancellationToken cancellationToken)
    {
        var result = new Dictionary<object, double>();
        foreach (var key in _index.Keys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var inLeft = left.TryGetValue(key, out var leftScore);
            var inRight = right.TryGetValue(key, out var rightScore);
            if (conjunctive ? inLeft && inRight : inLeft || inRight)
            {
                result.Add(key, leftScore + rightScore);
            }
        }

        return result;
    }

    /// <summary>Matches an analyzed leaf.</summary>
    /// <param name="text">Query text.</param>
    /// <param name="k1">Saturation parameter.</param>
    /// <param name="b">Length normalization parameter.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Leaf matches.</returns>
    private Dictionary<object, double> MatchText(string text, double k1, double b, CancellationToken cancellationToken)
    {
        var terms = Analyze(text, cancellationToken);
        var result = new Dictionary<object, double>();
        if (terms.Length > 0)
        {
            foreach (var hit in _index.Search([terms], false, k1, b, cancellationToken))
            {
                result.Add(hit.Key, hit.Value);
            }
        }

        return result;
    }

    /// <summary>Complements matches against the entire corpus.</summary>
    /// <param name="matches">Excluded matches.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Complement with zero scores.</returns>
    private Dictionary<object, double> Complement(Dictionary<object, double> matches, CancellationToken cancellationToken)
    {
        var result = new Dictionary<object, double>();
        foreach (var key in _index.Keys)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!matches.ContainsKey(key))
            {
                result.Add(key, 0);
            }
        }

        return result;
    }

    /// <summary>Analyzes changed documents lazily after the posting index has processed removals.</summary>
    /// <param name="documents">Added document keys and text.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Normalized positional terms in document order.</returns>
    private IEnumerable<KeyValuePair<object, IReadOnlyList<(string Text, int Position)>>> AnalyzeDocuments(
        IEnumerable<KeyValuePair<object, string>> documents,
        CancellationToken token)
    {
        foreach (var document in documents)
        {
            token.ThrowIfCancellationRequested();
            yield return new(document.Key, Analyze(document.Value, token));
        }
    }
}
