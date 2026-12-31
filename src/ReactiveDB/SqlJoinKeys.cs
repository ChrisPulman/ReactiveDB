// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Hashes SQL join keys without allocating composite tuples or boxed numeric conversions.</summary>
/// <param name="shared">Shared names for a multi-column join.</param>
/// <param name="nullSafe">Whether two null values are equal.</param>
/// <param name="policies">Optional comparison policy for each key in declaration order.</param>
internal sealed class SqlJoinKeys(string[] shared, bool nullSafe, SqlTextPolicy[]? policies = null) : IEqualityComparer<object>
{
    /// <summary>Represents an indexable SQL null for null-safe equality.</summary>
    private static readonly object NullKey = new();

    /// <summary>Policies of the current statement, resolved when the first key is read.</summary>
    private SqlCollation?[]? _collations;

    /// <summary>Compares lists by content and numbers across compatible CLR types.</summary>
    /// <param name="left">First key.</param>
    /// <param name="right">Second key.</param>
    /// <returns>Whether both keys compare equal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Equal(object? left, object? right) =>
        SqlKeyComparer.Equal(left, right, 0);

    /// <summary>Compares text according to its bound policy and preserves ordinary key semantics otherwise.</summary>
    /// <param name="left">First key.</param>
    /// <param name="right">Second key.</param>
    /// <param name="policy">Bound comparison policy.</param>
    /// <returns>Whether the values match.</returns>
    internal static bool Equal(object? left, object? right, SqlCollation? policy) =>
        policy is not null && left is string first && right is string second ? policy.Equals(first, second) : Equal(left, right);

    /// <summary>Hashes list contents and normalizes numeric values.</summary>
    /// <param name="value">Key value.</param>
    /// <returns>Hash code.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Hash(object? value) => SqlKeyComparer.Hash(value, 0);

    /// <summary>Hashes a key using the same policy as equality.</summary>
    /// <param name="value">Key value.</param>
    /// <param name="policy">Bound comparison policy.</param>
    /// <returns>Hash code.</returns>
    internal static int Hash(object? value, SqlCollation? policy) =>
        policy is not null && value is string text ? policy.GetHashCode(text) : Hash(value);

    /// <summary>Checks the type before a hash miss can bypass a collated comparison.</summary>
    /// <param name="value">Physical key.</param>
    /// <param name="policy">Key policy.</param>
    /// <returns>Unmodified key.</returns>
    /// <exception cref="FormatException">A collated key is neither text nor null.</exception>
    internal static object? Validate(object? value, SqlCollation? policy) =>
        policy is not null && value is not (null or string) ? throw SqlTextPolicy.NotText(value) : value;

    /// <summary>Reads a scalar key or reuses a source row as a composite key.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="column">Scalar key name.</param>
    /// <returns>Key or null for unmatchable rows.</returns>
    internal object Read(object row, string column)
    {
        if (shared.Length <= 1)
        {
            return Scalar(Validate(SqlJoinLink.Read(row, column), Policy(0)))!;
        }

        for (var index = 0; index < shared.Length; index++)
        {
            if (Validate(SqlJoinLink.Read(row, shared[index]), Policy(index)) is null)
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
            return Equal(x, y, Policy(0));
        }

        for (var index = 0; index < shared.Length; index++)
        {
            var name = shared[index];
            if (!Equal(SqlJoinLink.Read(x, name), SqlJoinLink.Read(y, name), Policy(index)))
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
            return Hash(obj, Policy(0));
        }

        var hash = default(HashCode);
        for (var index = 0; index < shared.Length; index++)
        {
            hash.Add(Hash(SqlJoinLink.Read(obj, shared[index]), Policy(index)));
        }

        return hash.ToHashCode();
    }

    /// <summary>Gets the policy of one key.</summary>
    /// <param name="index">Key position.</param>
    /// <returns>Collation, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private SqlCollation? Policy(int index) => policies is null ? null : (_collations ??= Array.ConvertAll(policies, static policy => policy.Current))[index];
}
