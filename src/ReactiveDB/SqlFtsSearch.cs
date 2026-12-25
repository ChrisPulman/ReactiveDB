// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Evaluates full-text queries for a single statement binding.</summary>
/// <param name="table">Table with a full-text index.</param>
/// <param name="selected">Optional field projection.</param>
/// <param name="k">Term saturation.</param>
/// <param name="b">Document length normalization.</param>
/// <param name="conjunctive">Whether adjacent terms require all matches.</param>
internal sealed class SqlFtsSearch(SqlTable table, SqlFtsDefinition? selected = null, double k = 1.2, double b = 0.75, bool conjunctive = true)
{
    /// <summary>Document, query and four normalized options.</summary>
    internal const int OptionArity = 6;

    /// <summary>Publishes a complete query and its scores together for concurrent readers.</summary>
    private Tuple<string, Dictionary<object, double>>? _last;

    /// <summary>Binds constant search options once per statement.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="table">Indexed source.</param>
    /// <param name="args">Readers in signature order.</param>
    /// <returns>Search over the requested fields and ranking parameters.</returns>
    /// <exception cref="FormatException">An option has an invalid value.</exception>
    internal static SqlFtsSearch Create<T>(SqlTable table, List<Func<T, object?>> args)
    {
        if (args.Count != OptionArity)
        {
            return new(table);
        }

        const int fieldPosition = 2;
        const int saturationPosition = 3;
        const int lengthPosition = 4;
        const int modePosition = 5;
        var selection = args[fieldPosition](default!) switch
        {
            null => null,
            string fields => table.FullText!.SelectFields(table.Layout, fields),
            _ => throw new FormatException("Full-text fields must be a comma-separated string."),
        };
        var saturation = Number(args[saturationPosition](default!));
        var normalization = Number(args[lengthPosition](default!));
        if (normalization > 1)
        {
            throw new FormatException("BM25 b must be in the range 0 to 1.");
        }

        var mode = args[modePosition](default!) switch
        {
            bool flag => flag,
            0 or 0L => false,
            1 or 1L => true,
            _ => throw new FormatException("conjunctive must be a Boolean, 0 or 1."),
        };
        return new(table, selection, saturation, normalization, mode);
    }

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

        var result = Volatile.Read(ref _last);
        if (result is null || !string.Equals(result.Item1, text, StringComparison.Ordinal))
        {
            var parsed = FullTextQueryParser.Parse(text, token, conjunctive);
            if (table.FullTextIndex is not { } index)
            {
                throw new InvalidOperationException("The table has no full-text index.");
            }

            if (selected is not null && selected != table.FullText)
            {
                index = index.Project(table, selected, token);
            }

            result = Tuple.Create(text, index.Scores(parsed, k, b, token));
            Volatile.Write(ref _last, result);
        }

        return result.Item2.TryGetValue(key, out var score) ? score : null;
    }

    /// <summary>Validates a numeric ranking constant.</summary>
    /// <param name="value">Bound option value.</param>
    /// <returns>Finite nonnegative option.</returns>
    /// <exception cref="FormatException">The value is invalid.</exception>
    private static double Number(object? value)
    {
        var number = SqlComparison.IsNumber(value) ? SqlWideMath.ToDouble(value) : double.NaN;
        return double.IsFinite(number) && number >= 0 ? number : throw new FormatException("BM25 parameters must be finite nonnegative numbers.");
    }
}
