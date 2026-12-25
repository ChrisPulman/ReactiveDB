// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Part of a text with one meaning.</summary>
/// <param name="Start">Offset of the first character.</param>
/// <param name="Length">Number of characters.</param>
/// <param name="Kind">Meaning.</param>
internal readonly record struct CodeToken(int Start, int Length, CodeTokenKind Kind)
{
    /// <summary>Gets the offset after the last character.</summary>
    internal int End => Start + Length;

    /// <summary>Reads the token.</summary>
    /// <param name="text">Text that contains it.</param>
    /// <returns>Its characters.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<char> In(ReadOnlySpan<char> text) => text.Slice(Start, Length);

    /// <summary>Compares the token with a word or symbol without regard to case.</summary>
    /// <param name="text">Text that contains it.</param>
    /// <param name="word">Expected word.</param>
    /// <returns>Whether they match. Quoted text never matches.</returns>
    internal bool Is(ReadOnlySpan<char> text, string word) =>
        Length == word.Length && Kind is not (CodeTokenKind.Text or CodeTokenKind.Name or CodeTokenKind.Comment) && In(text).Equals(word, StringComparison.OrdinalIgnoreCase);
}
