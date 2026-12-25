// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.State.Code.Patterns;

namespace ReactiveDB.UI.State.Code;

/// <summary>What to find in a text.</summary>
/// <param name="Text">Text or regular expression.</param>
/// <param name="MatchCase">Whether capital letters differ from small ones.</param>
/// <param name="WholeWords">Whether the found text must not be a part of a longer word.</param>
/// <param name="IsExpression">Whether the text is a regular expression.</param>
internal sealed record CodeSearch(string Text, bool MatchCase, bool WholeWords, bool IsExpression)
{
    /// <summary>Largest number of found places.</summary>
    internal const int MaximumMatches = 100_000;

    /// <summary>Finds every place.</summary>
    /// <param name="text">Text to search.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Offsets and lengths in order, limited to <see cref="MaximumMatches"/>.</returns>
    /// <exception cref="FormatException">The regular expression is not valid.</exception>
    internal List<(int Start, int Length)> Find(string text, CancellationToken cancellationToken) =>
        IsExpression ? Read(text, MaximumMatches, cancellationToken).ConvertAll(static match => (match[0], match[1] - match[0])) : FindText(text, MaximumMatches, cancellationToken);

    /// <summary>Replaces every place.</summary>
    /// <param name="text">Text to change.</param>
    /// <param name="replacement">New text. In regular expressions $1 stands for the first group.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The changed text and the number of replaced places.</returns>
    /// <exception cref="FormatException">The regular expression is not valid.</exception>
    internal (string Text, int Count) ReplaceAll(string text, string replacement, CancellationToken cancellationToken)
    {
        var matches = IsExpression
            ? Read(text, int.MaxValue, cancellationToken)
            : FindText(text, int.MaxValue, cancellationToken).ConvertAll(static match => (int[])[match.Start, match.Start + match.Length]);
        var result = new StringBuilder(text.Length);
        var copied = 0;
        foreach (var match in matches)
        {
            _ = result.Append(text.AsSpan(copied, match[0] - copied)).Append(Expand(text, match, replacement));
            copied = match[1];
        }

        return (result.Append(text.AsSpan(copied)).ToString(), matches.Count);
    }

    /// <summary>Gets the new text for one place.</summary>
    /// <param name="text">Text that contains it.</param>
    /// <param name="start">Offset of the place.</param>
    /// <param name="replacement">New text.</param>
    /// <returns>The replacement with its groups.</returns>
    internal string Expand(string text, int start, string replacement) =>
        IsExpression && Compile().Match(text, start, CancellationToken.None) is { } match ? Expand(text, match, replacement) : replacement;

    /// <summary>Reports whether a part of a text is not surrounded by other letters.</summary>
    /// <param name="text">Text.</param>
    /// <param name="start">Offset of the part.</param>
    /// <param name="end">Offset after the part.</param>
    /// <returns>Whether it consists of whole words.</returns>
    private static bool IsWhole(string text, int start, int end) =>
        (start == 0 || !CodeMotion.IsWord(text[start - 1])) && (end == text.Length || !CodeMotion.IsWord(text[end]));

    /// <summary>Inserts the groups of a match into the new text.</summary>
    /// <param name="text">Text that contains the match.</param>
    /// <param name="match">Offsets of the groups.</param>
    /// <param name="replacement">New text.</param>
    /// <returns>The replacement with its groups, line endings and tabs.</returns>
    private string Expand(string text, int[] match, string replacement)
    {
        if (!IsExpression)
        {
            return replacement;
        }

        var result = new StringBuilder();
        for (var index = 0; index < replacement.Length; index++)
        {
            var next = index + 1 < replacement.Length ? replacement[index + 1] : '\0';
            var (part, length) = (replacement[index], next) switch
            {
                ('$', '$') => ("$", 1),
                ('$', >= '0' and <= '9') => (Group(next - '0'), 1),
                ('\\', 'n') => ("\n", 1),
                ('\\', 't') => ("\t", 1),
                ('\\', '\\') => (@"\", 1),
                _ => (replacement[index].ToString(), 0),
            };
            _ = result.Append(part);
            index += length;
        }

        return result.ToString();

        string Group(int number)
        {
            var slot = number + number;
            return slot < match.Length && match[slot] >= 0 ? text[match[slot]..match[slot + 1]] : string.Empty;
        }
    }

    /// <summary>Compiles the regular expression.</summary>
    /// <returns>The expression.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Pattern Compile() => Pattern.Compile(WholeWords ? $@"\b(?:{Text})\b" : Text, !MatchCase);

    /// <summary>Finds the matches of a regular expression that are not empty.</summary>
    /// <param name="text">Text to search.</param>
    /// <param name="limit">Largest number of matches.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Offsets of the groups of each match.</returns>
    private List<int[]> Read(string text, int limit, CancellationToken cancellationToken)
    {
        var result = new List<int[]>();
        var pattern = Compile();
        var offset = 0;
        while (result.Count < limit && offset <= text.Length && pattern.Match(text, offset, cancellationToken) is { } match)
        {
            var isEmpty = match[1] == match[0];
            offset = isEmpty ? match[1] + 1 : match[1];
            if (!isEmpty)
            {
                result.Add(match);
            }
        }

        return result;
    }

    /// <summary>Finds a text as it is written.</summary>
    /// <param name="text">Text to search.</param>
    /// <param name="limit">Largest number of places.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Offsets and lengths.</returns>
    private List<(int Start, int Length)> FindText(string text, int limit, CancellationToken cancellationToken)
    {
        var result = new List<(int Start, int Length)>();
        var comparison = MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var offset = 0;
        while (result.Count < limit && text.IndexOf(Text, offset, comparison) is >= 0 and var start)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = start + Text.Length;
            var isInside = WholeWords && !IsWhole(text, start, end);
            offset = isInside ? start + 1 : end;
            if (!isInside)
            {
                result.Add((start, Text.Length));
            }
        }

        return result;
    }
}
