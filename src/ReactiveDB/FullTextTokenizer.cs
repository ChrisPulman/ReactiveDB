// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Immutable configuration for the shared document and query tokenizer.</summary>
internal sealed class FullTextTokenizer
{
    /// <summary>The supported configuration version.</summary>
    internal const int CurrentVersion = 1;

    /// <summary>Whether to lowercase terms.</summary>
    private readonly bool _lowercase;

    /// <summary>Whether to remove combining marks.</summary>
    private readonly bool _removeDiacritics;

    /// <summary>Whether to stem normalized lowercase English words.</summary>
    private readonly bool _porter;

    /// <summary>Optional pinned language algorithm.</summary>
    private readonly string? _language;

    /// <summary>Normalized excluded terms.</summary>
    private readonly HashSet<string> _stopwords = [];

    /// <summary>Initializes a new instance of the <see cref="FullTextTokenizer"/> class.</summary>
    /// <param name="version">Configuration version.</param>
    /// <param name="lowercase">Apply invariant lowercase.</param>
    /// <param name="removeDiacritics">Remove decomposed combining marks.</param>
    /// <param name="stopwords">Terms to omit.</param>
    /// <param name="porter">Apply the Porter algorithm after normalization.</param>
    /// <param name="language">Optional Swedish or Norwegian algorithm.</param>
    /// <exception cref="ArgumentNullException">Stopwords or an entry is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Version is unsupported.</exception>
    internal FullTextTokenizer(int version, bool lowercase, bool removeDiacritics, IEnumerable<string> stopwords, bool porter = false, string? language = null)
    {
        ArgumentNullException.ThrowIfNull(stopwords);
        ArgumentOutOfRangeException.ThrowIfNotEqual(version, CurrentVersion);

        _lowercase = lowercase;
        _porter = porter;
        _language = language;
        _removeDiacritics = removeDiacritics;
        foreach (var word in stopwords)
        {
            ArgumentNullException.ThrowIfNull(word);
            _ = _stopwords.Add(Normalize(word));
        }
    }

    /// <summary>Tokenizes document or query text using identical rules.</summary>
    /// <param name="text">Source text.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Tokens in source order.</returns>
    internal IReadOnlyList<FullTextToken> Tokenize(string text, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        var result = new List<FullTextToken>();
        var offset = 0;
        var start = -1;
        var position = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var category = Rune.GetUnicodeCategory(rune);
            var isWord = IsWord(rune, category);
            var isMark = category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
            if (isWord || (isMark && start >= 0))
            {
                if (start < 0)
                {
                    start = offset;
                }
            }
            else if (start >= 0)
            {
                Add(text, start, offset, position, result);
                position++;
                start = -1;
            }

            offset += rune.Utf16SequenceLength;
        }

        if (start >= 0)
        {
            Add(text, start, offset, position, result);
        }

        return result;
    }

    /// <summary>Tests whether a scalar starts a word.</summary>
    /// <param name="rune">Scalar.</param>
    /// <param name="category">Category.</param>
    /// <returns>Whether the scalar starts a word.</returns>
    private static bool IsWord(Rune rune, UnicodeCategory category) => Rune.IsLetterOrDigit(rune) || category == UnicodeCategory.PrivateUse;

    /// <summary>Adds a word unless excluded by the configured stopwords.</summary>
    /// <param name="text">Source.</param>
    /// <param name="start">Start offset.</param>
    /// <param name="end">Exclusive end.</param>
    /// <param name="position">Word position.</param>
    /// <param name="result">Destination.</param>
    private void Add(string text, int start, int end, int position, List<FullTextToken> result)
    {
        var term = Normalize(text[start..end]);
        if (!_stopwords.Contains(term))
        {
            result.Add(new(term, start, end - start, position));
        }
    }

    /// <summary>Normalizes a term independently of process culture.</summary>
    /// <param name="text">Term.</param>
    /// <returns>Normalized term.</returns>
    private string Normalize(string text)
    {
        var normalized = System.Text.Ascii.IsValid(text) ? NormalizeAscii(text) : NormalizeUnicode(text);
        if (_language is { } language)
        {
            return FullTextScandinavian.Stem(normalized, language);
        }

        return _porter ? FullTextPorter.Stem(normalized) : normalized;
    }

    /// <summary>Skips decomposition and per-rune string creation for ASCII terms.</summary>
    /// <param name="text">ASCII token.</param>
    /// <returns>Case-adjusted token.</returns>
    private string NormalizeAscii(string text) => _lowercase ? text.ToLowerInvariant() : text;

    /// <summary>Applies the configured Unicode normalization rules.</summary>
    /// <param name="text">Source token.</param>
    /// <returns>Normalized token.</returns>
    private string NormalizeUnicode(string text)
    {
        var decomposed = UnicodeCanonical.Decompose(text);
        var result = new StringBuilder(decomposed.Length);
        foreach (var rune in decomposed.EnumerateRunes())
        {
            if (_removeDiacritics && Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
            {
                continue;
            }

            _ = result.Append(_lowercase ? Rune.ToLowerInvariant(rune).ToString() : rune.ToString());
        }

        return UnicodeCanonical.Compose(result.ToString());
    }
}
