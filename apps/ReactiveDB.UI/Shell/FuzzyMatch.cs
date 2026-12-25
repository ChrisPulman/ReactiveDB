// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Ranks texts by how well they contain the typed letters in order.</summary>
internal static class FuzzyMatch
{
    /// <summary>Result for a text that does not contain every letter.</summary>
    internal const int None = int.MinValue;

    /// <summary>Points for each letter.</summary>
    private const int LetterScore = 1;

    /// <summary>Points for a letter that follows the previous match.</summary>
    private const int RunScore = 6;

    /// <summary>Points for a letter at the start of a word.</summary>
    private const int WordScore = 8;

    /// <summary>Points for a letter at the start of the text.</summary>
    private const int StartScore = 4;

    /// <summary>Points for a word that appears in one piece.</summary>
    private const int ExactScore = 30;

    /// <summary>Characters of the text that cost one point.</summary>
    private const int LengthPenalty = 8;

    /// <summary>Scores a text. Words can appear in any order.</summary>
    /// <param name="pattern">Typed letters.</param>
    /// <param name="text">Text to search.</param>
    /// <returns>Higher values for better matches, or <see cref="None"/>.</returns>
    internal static int Score(ReadOnlySpan<char> pattern, ReadOnlySpan<char> text)
    {
        var total = -text.Length / LengthPenalty;
        foreach (var range in pattern.Split(' '))
        {
            var word = pattern[range];
            if (word.IsEmpty)
            {
                continue;
            }

            var score = ScoreWord(word, text);
            if (score == None)
            {
                return None;
            }

            total += score;
        }

        return total;
    }

    /// <summary>Scores a sentence, in which only the start of a whole word counts, because scattered letters appear in every long text.</summary>
    /// <param name="pattern">Typed words in any order.</param>
    /// <param name="text">Sentence to search.</param>
    /// <returns>A value below the ones of titles, or <see cref="None"/>.</returns>
    internal static int ScoreWords(ReadOnlySpan<char> pattern, ReadOnlySpan<char> text)
    {
        var total = -text.Length / LengthPenalty;
        foreach (var range in pattern.Split(' '))
        {
            var word = pattern[range];
            if (!word.IsEmpty && !HasWord(word, text))
            {
                return None;
            }

            total += word.Length * LetterScore;
        }

        return total;
    }

    /// <summary>Finds a word by its first letters.</summary>
    /// <param name="word">Typed letters.</param>
    /// <param name="text">Text to search.</param>
    /// <returns>Whether a word starts with the letters.</returns>
    private static bool HasWord(ReadOnlySpan<char> word, ReadOnlySpan<char> text)
    {
        var start = 0;
        while (text[start..].IndexOf(word, StringComparison.OrdinalIgnoreCase) is >= 0 and var next)
        {
            start += next;
            if (IsWordStart(text, start))
            {
                return true;
            }

            start++;
        }

        return false;
    }

    /// <summary>Scores one typed word.</summary>
    /// <param name="word">Typed letters.</param>
    /// <param name="text">Text to search.</param>
    /// <returns>The score, or <see cref="None"/>.</returns>
    private static int ScoreWord(ReadOnlySpan<char> word, ReadOnlySpan<char> text)
    {
        var whole = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        if (whole >= 0)
        {
            return ExactScore + (word.Length * RunScore) + (IsWordStart(text, whole) ? WordScore : 0) + (whole == 0 ? StartScore : 0);
        }

        // Initials such as "nq" for "New query" come first. Preferring them can skip letters that are needed later, so plain order is tried next.
        var score = ScoreLetters(word, text, true);
        return score == None ? ScoreLetters(word, text, false) : score;
    }

    /// <summary>Scores letters that appear in order.</summary>
    /// <param name="word">Typed letters.</param>
    /// <param name="text">Text to search.</param>
    /// <param name="initials">Whether the start of a later word is better than the next occurrence.</param>
    /// <returns>The score, or <see cref="None"/>.</returns>
    private static int ScoreLetters(ReadOnlySpan<char> word, ReadOnlySpan<char> text, bool initials)
    {
        var score = 0;
        var previous = -1;
        foreach (var letter in word)
        {
            var next = Next(text, letter, previous + 1, initials);
            if (next < 0)
            {
                return None;
            }

            score += LetterScore + (next == previous + 1 ? RunScore : 0) + (IsWordStart(text, next) ? WordScore : 0);
            previous = next;
        }

        return score;
    }

    /// <summary>Finds a letter.</summary>
    /// <param name="text">Text to search.</param>
    /// <param name="letter">Letter in any case.</param>
    /// <param name="start">First position.</param>
    /// <param name="initials">Whether the start of a later word is preferred.</param>
    /// <returns>The position, or -1.</returns>
    private static int Next(ReadOnlySpan<char> text, char letter, int start, bool initials)
    {
        var first = -1;
        for (var index = start; index < text.Length; index++)
        {
            if (char.ToUpperInvariant(text[index]) != char.ToUpperInvariant(letter))
            {
                continue;
            }

            if (!initials || index == start || IsWordStart(text, index))
            {
                return index;
            }

            first = first < 0 ? index : first;
        }

        return first;
    }

    /// <summary>Reports whether a letter starts a word.</summary>
    /// <param name="text">Text.</param>
    /// <param name="index">Position.</param>
    /// <returns>Whether the letter follows a separator or a lowercase letter.</returns>
    private static bool IsWordStart(ReadOnlySpan<char> text, int index) =>
        index == 0 || !char.IsLetterOrDigit(text[index - 1]) || (char.IsUpper(text[index]) && char.IsLower(text[index - 1]));
}
