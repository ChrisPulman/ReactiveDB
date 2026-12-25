// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Patterns;

/// <summary>Characters that one step accepts.</summary>
/// <param name="ignoreCase">Whether capital and small letters are equal.</param>
internal sealed class PatternSet(bool ignoreCase)
{
    /// <summary>First and last character of each range.</summary>
    private readonly List<(char First, char Last)> _ranges = [];

    /// <summary>Kinds of characters, written as the letter of their escape.</summary>
    private readonly List<char> _kinds = [];

    /// <summary>Gets or sets a value indicating whether every other character is accepted.</summary>
    internal bool IsNegated { get; set; }

    /// <summary>Reports whether a character is accepted by the escape with a letter.</summary>
    /// <param name="kind">Letter such as d, w or s. Capital letters accept the other characters.</param>
    /// <param name="character">Character.</param>
    /// <returns>Whether it belongs to the kind.</returns>
    internal static bool IsKind(char kind, char character) => kind switch
    {
        'd' => char.IsDigit(character),
        'w' => char.IsLetterOrDigit(character) || character is '_',
        's' => char.IsWhiteSpace(character),
        _ => !IsKind(char.ToLowerInvariant(kind), character),
    };

    /// <summary>Adds a range of characters.</summary>
    /// <param name="first">First character.</param>
    /// <param name="last">Last character.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(char first, char last) => _ranges.Add((first, last));

    /// <summary>Adds a kind of characters.</summary>
    /// <param name="kind">Letter of the escape.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Add(char kind) => _kinds.Add(kind);

    /// <summary>Reports whether a character is accepted.</summary>
    /// <param name="character">Character.</param>
    /// <returns>Whether the step continues.</returns>
    internal bool Accepts(char character)
    {
        var isFound = Contains(character) || (ignoreCase && char.IsLetter(character) && (Contains(char.ToLowerInvariant(character)) || Contains(char.ToUpperInvariant(character))));
        return isFound != IsNegated;
    }

    /// <summary>Reports whether a character is listed.</summary>
    /// <param name="character">Character.</param>
    /// <returns>Whether a range or kind contains it.</returns>
    private bool Contains(char character)
    {
        foreach (var (first, last) in _ranges)
        {
            if (character >= first && character <= last)
            {
                return true;
            }
        }

        foreach (var kind in _kinds)
        {
            if (IsKind(kind, character))
            {
                return true;
            }
        }

        return false;
    }
}
