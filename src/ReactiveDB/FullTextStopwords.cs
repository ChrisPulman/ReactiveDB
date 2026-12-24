// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Validates and separates configured full-text stopwords.</summary>
internal static class FullTextStopwords
{
    /// <summary>Parses unquoted, whitespace-separated stopwords.</summary>
    /// <param name="text">Stopword option payload.</param>
    /// <returns>Original terms in input order, or an empty list.</returns>
    /// <exception cref="ArgumentNullException">The payload is null.</exception>
    /// <exception cref="FormatException">A term is not a single tokenizer word.</exception>
    internal static string[] Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.AsSpan().Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        foreach (var word in words)
        {
            if (!IsWord(word))
            {
                throw new FormatException("Stopwords must contain individual words.");
            }
        }

        return words;
    }

    /// <summary>Captures distinct terms visible at index creation.</summary>
    /// <param name="table">Source relation with one text column.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>Owned stopword list or null for an empty source.</returns>
    /// <exception cref="FormatException">The schema or a term is invalid.</exception>
    internal static string[]? Capture(SqlTable table, CancellationToken token)
    {
        var columns = table.Layout.Columns;
        if (columns.Length != 1 || !SqlFtsDefinition.IsText(columns[0]))
        {
            throw new FormatException("A stopword table requires exactly one text column.");
        }

        var words = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in table.Data.Current.Rows.Values)
        {
            token.ThrowIfCancellationRequested();
            if (record.Values[0] is not string word || !IsWord(word))
            {
                throw new FormatException("Every stopword row must contain one non-null word.");
            }

            _ = words.Add(word);
        }

        if (words.Count == 0)
        {
            return null;
        }

        var captured = new string[words.Count];
        words.CopyTo(captured);
        return captured;
    }

    /// <summary>Checks that a value forms exactly one tokenizer word.</summary>
    /// <param name="word">Candidate term.</param>
    /// <returns>Whether the term contains only word scalars and permitted combining marks.</returns>
    internal static bool IsWord(string word)
    {
        if (string.IsNullOrEmpty(word))
        {
            return false;
        }

        var started = false;
        foreach (var rune in word.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (Rune.IsLetterOrDigit(rune) || category == UnicodeCategory.PrivateUse)
            {
                started = true;
                continue;
            }

            if (!started || category is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark))
            {
                return false;
            }
        }

        return started;
    }
}
