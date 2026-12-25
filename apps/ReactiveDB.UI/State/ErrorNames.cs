// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.State;

/// <summary>Tells apart mistakes that sources report with the same message, by the word that they quote.</summary>
internal static class ErrorNames
{
    /// <summary>Words of JSON without quotes.</summary>
    private static readonly string[] JsonWords = ["true", "false", "null"];

    /// <summary>Reports whether a word can name a column.</summary>
    /// <param name="word">Word, perhaps with a table before it.</param>
    /// <returns>Whether it is quoted, or neither a keyword nor a symbol.</returns>
    internal static bool IsColumn(string word)
    {
        var last = word.AsSpan(word.LastIndexOf('.') + 1);
        return last is ['"', ..] || (!last.IsEmpty && (char.IsLetter(last[0]) || last[0] is '_') && CodeSyntax.Native.Words.Classify(last) is not CodeTokenKind.Keyword);
    }

    /// <summary>Reports whether a JSON value is correct so far, so that only its end is missing.</summary>
    /// <param name="value">Last digit of a number, or the start of a word without quotes.</param>
    /// <returns>Whether the text stops inside the value.</returns>
    internal static bool IsCutJson(string value) => value is [>= '0' and <= '9'] || Array.Exists(JsonWords, word => word.StartsWith(value, StringComparison.Ordinal));
}
