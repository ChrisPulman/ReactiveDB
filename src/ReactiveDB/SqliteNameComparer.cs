// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Matches SQLite names by folding ASCII letters only, preserving all non-ASCII code units.</summary>
internal sealed class SqliteNameComparer : IEqualityComparer<string>
{
    /// <summary>Gets the stateless identifier comparer.</summary>
    internal static SqliteNameComparer Instance { get; } = new();

    /// <inheritdoc/>
    public bool Equals(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return true;
        }

        if (x is null || y is null || x.Length != y.Length)
        {
            return false;
        }

        for (var index = 0; index < x.Length; index++)
        {
            if (Fold(x[index]) != Fold(y[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public int GetHashCode(string obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        HashCode hash = default;
        foreach (var character in obj)
        {
            hash.Add(Fold(character));
        }

        return hash.ToHashCode();
    }

    /// <summary>Converts only lowercase ASCII letters to uppercase.</summary>
    /// <param name="value">Identifier character.</param>
    /// <returns>Canonical character.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static char Fold(char value) => value is >= 'a' and <= 'z' ? (char)(value - ('a' - 'A')) : value;
}
