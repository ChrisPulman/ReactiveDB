// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>Creates collections of SQL words and names, which are compared without regard to case.</summary>
internal static class NativeWords
{
    /// <summary>Creates a set that can be searched without allocating text.</summary>
    /// <param name="words">Words.</param>
    /// <returns>The lookup.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Lookup(params string[] words) => Set(words).GetAlternateLookup<ReadOnlySpan<char>>();

#if NET11_0_OR_GREATER
    /// <summary>Creates a set.</summary>
    /// <param name="words">Words.</param>
    /// <returns>The set.</returns>
    internal static HashSet<string> Set(params IEnumerable<string> words) => [with(StringComparer.OrdinalIgnoreCase), .. words];

    /// <summary>Creates an empty dictionary.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <returns>The dictionary.</returns>
    internal static Dictionary<string, T> Map<T>() => [with(StringComparer.OrdinalIgnoreCase)];
#else
    /// <summary>Creates a set.</summary>
    /// <param name="words">Words.</param>
    /// <returns>The set.</returns>
    internal static HashSet<string> Set(params IEnumerable<string> words) => new(words, StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates an empty dictionary.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <returns>The dictionary.</returns>
    internal static Dictionary<string, T> Map<T>() => new(StringComparer.OrdinalIgnoreCase);
#endif
}
