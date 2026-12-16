// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Hashes SQL join keys without allocating composite tuples or boxed numeric conversions.</summary>
/// <param name="shared">Shared names for a multi-column join.</param>
/// <param name="nullSafe">Whether two null values are equal.</param>
internal sealed class SqlJoinKeys(string[] shared, bool nullSafe) : IEqualityComparer<object>
{
    /// <summary>Represents an indexable SQL null for null-safe equality.</summary>
    private static readonly object NullKey = new();

    /// <summary>Compares lists by content and numbers across compatible CLR types.</summary>
    /// <param name="left">First key.</param>
    /// <param name="right">Second key.</param>
    /// <returns>Whether both keys compare equal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Equal(object? left, object? right) =>
        SqlKeyComparer.Equal(left, right, 0);

    /// <summary>Hashes list contents and normalizes numeric values.</summary>
    /// <param name="value">Key value.</param>
    /// <returns>Hash code.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Hash(object? value) => SqlKeyComparer.Hash(value, 0);

    /// <summary>Reads a scalar key or reuses a source row as a composite key.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="column">Scalar key name.</param>
    /// <returns>Key or null for unmatchable rows.</returns>
    internal object Read(object row, string column)
    {
        if (shared.Length <= 1)
        {
            return Scalar(SqlJoinLink.Read(row, column))!;
        }

        foreach (var name in shared)
        {
            if (SqlJoinLink.Read(row, name) is null)
            {
                return null!;
            }
        }

        return row;
    }

    /// <summary>Maps a scalar null to a comparable key only for null-safe joins.</summary>
    /// <param name="value">Column value.</param>
    /// <returns>Comparable key or null to skip the row.</returns>
    internal object? Scalar(object? value) => value ?? (nullSafe ? NullKey : null);

    /// <inheritdoc/>
    bool IEqualityComparer<object>.Equals(object? x, object? y)
    {
        if (shared.Length <= 1)
        {
            return Equal(x!, y!);
        }

        foreach (var name in shared)
        {
            if (!Equal(SqlJoinLink.Read(x, name)!, SqlJoinLink.Read(y, name)!))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    int IEqualityComparer<object>.GetHashCode(object obj)
    {
        if (shared.Length <= 1)
        {
            return Hash(obj);
        }

        var hash = default(HashCode);
        foreach (var name in shared)
        {
            hash.Add(Hash(SqlJoinLink.Read(obj, name)!));
        }

        return hash.ToHashCode();
    }
}
