// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Evaluates full-text queries for a single statement binding.</summary>
/// <param name="table">Table with a full-text index.</param>
internal sealed class SqlFtsSearch(SqlTable table)
{
    /// <summary>Default BM25 term saturation.</summary>
    private const double Saturation = 1.2;

    /// <summary>Default BM25 document length normalization.</summary>
    private const double Normalization = 0.75;

    /// <summary>Last successfully evaluated query.</summary>
    private string? _query;

    /// <summary>Scores indexed by key for the last query.</summary>
    private Dictionary<object, double>? _scores;

    /// <summary>Returns the score for a matching document, or SQL null.</summary>
    /// <param name="key">Document key.</param>
    /// <param name="query">Boolean search expression.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Relevance score or null when the document does not match.</returns>
    /// <exception cref="FormatException">The query is not text or has invalid syntax.</exception>
    /// <exception cref="InvalidOperationException">The table has no full-text index.</exception>
    internal double? Match(object? key, object? query, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (key is null || query is null)
        {
            return null;
        }

        if (query is not string text)
        {
            throw new FormatException("Full-text query must be text.");
        }

        if (_scores is null || !string.Equals(_query, text, StringComparison.Ordinal))
        {
            var parsed = FullTextQueryParser.Parse(text, token);
            if (table.FullTextIndex is not { } index)
            {
                throw new InvalidOperationException("The table has no full-text index.");
            }

            _scores = index.Scores(parsed, Saturation, Normalization, token);
            _query = text;
        }

        return _scores.TryGetValue(key, out var score) ? score : null;
    }
}
