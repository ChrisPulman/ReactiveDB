// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.State;

/// <summary>Advice for one known message.</summary>
/// <param name="Code">Provider code, or null when only the text identifies the failure.</param>
/// <param name="Before">Text before the name in the message, or null when the code is sufficient.</param>
/// <param name="After">Text after the name, an empty string when the name is the rest of the message, or null when the message has no name.</param>
/// <param name="Message">Explanation. <c>{name}</c> stands for the name.</param>
/// <param name="Hint">Advice, or null.</param>
/// <param name="Kind">Meaning of the name.</param>
internal sealed record ErrorRule(string? Code, string? Before, string? After, string Message, string? Hint = null, NameKind Kind = NameKind.None)
{
    /// <summary>Placeholder replaced by the name.</summary>
    private const string Placeholder = "{name}";

    /// <summary>Gets a value indicating whether the advice belongs only to words that can name a column, because the message also names keywords and symbols.</summary>
    internal bool NeedsName { get; init; }

    /// <summary>Inserts the name.</summary>
    /// <param name="text">Explanation or advice.</param>
    /// <param name="name">Name in the message.</param>
    /// <returns>Readable text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Fill(string text, string name) => text.Replace(Placeholder, name, StringComparison.Ordinal);

    /// <summary>Checks whether this advice belongs to a message.</summary>
    /// <param name="code">Provider code, or null.</param>
    /// <param name="text">Message of the source.</param>
    /// <param name="name">Name in the message, or an empty string.</param>
    /// <returns>Whether the advice applies.</returns>
    internal bool Matches(string? code, string text, out string name)
    {
        name = string.Empty;
        if (Code is not null && Code != code)
        {
            return false;
        }

        if (Before is null)
        {
            return true;
        }

        var start = text.IndexOf(Before, StringComparison.Ordinal);
        if (start < 0 || After is null)
        {
            return start >= 0;
        }

        start += Before.Length;
        var end = After.Length == 0 ? text.Length : text.IndexOf(After, start, StringComparison.Ordinal);
        if (end < 0)
        {
            return false;
        }

        name = text[start..end];
        return !NeedsName || IsName(name);
    }

    /// <summary>Reports whether a word can name a column.</summary>
    /// <param name="word">Word, perhaps with a table before it.</param>
    /// <returns>Whether it is quoted, or neither a keyword nor a symbol.</returns>
    private static bool IsName(string word)
    {
        var last = word.AsSpan(word.LastIndexOf('.') + 1);
        return last is ['"', ..] || (!last.IsEmpty && (char.IsLetter(last[0]) || last[0] is '_') && CodeSyntax.Native.Words.Classify(last) is not CodeTokenKind.Keyword);
    }
}
