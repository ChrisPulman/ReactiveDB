// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A nullable integer or ordinal text component of a SQL grouping key.</summary>
/// <param name="Number">The integer value, if present.</param>
/// <param name="Text">The text value, if present.</param>
internal readonly record struct SqlGroupCell(long? Number, string? Text)
{
    /// <summary>Compares stored grouping keys and temporary spans using the same value semantics.</summary>
    internal sealed class Comparer : IEqualityComparer<SqlGroupCell[]>, IAlternateEqualityComparer<ReadOnlySpan<SqlGroupCell>, SqlGroupCell[]>
    {
        /// <summary>Determines whether two stored keys have equal components in order.</summary>
        /// <param name="x">The first key.</param>
        /// <param name="y">The second key.</param>
        /// <returns>Whether the keys are equal.</returns>
        public bool Equals(SqlGroupCell[]? x, SqlGroupCell[]? y) => ReferenceEquals(x, y) || (x is not null && y is not null && Equals(x.AsSpan(), y));

        /// <summary>Compares a temporary key with a stored key without allocating.</summary>
        /// <param name="alternate">The temporary key.</param>
        /// <param name="other">The stored key.</param>
        /// <returns>Whether all components match in order.</returns>
        public bool Equals(ReadOnlySpan<SqlGroupCell> alternate, SqlGroupCell[] other)
        {
            if (alternate.Length != other.Length)
            {
                return false;
            }

            for (var i = 0; i < alternate.Length; i++)
            {
                if (alternate[i].Number != other[i].Number || !string.Equals(alternate[i].Text, other[i].Text, StringComparison.Ordinal))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Computes an order sensitive hash of a stored key.</summary>
        /// <param name="obj">The stored key.</param>
        /// <returns>The key hash, or zero for a null key.</returns>
        public int GetHashCode(SqlGroupCell[]? obj) => obj is null ? 0 : GetHashCode(obj.AsSpan());

        /// <summary>Computes an order sensitive hash without allocating a stored key.</summary>
        /// <param name="alternate">The temporary key.</param>
        /// <returns>The key hash.</returns>
        public int GetHashCode(ReadOnlySpan<SqlGroupCell> alternate)
        {
            var hash = default(HashCode);
            foreach (var cell in alternate)
            {
                hash.Add(cell.Number);
                hash.Add(cell.Text, StringComparer.Ordinal);
            }

            return hash.ToHashCode();
        }

        /// <summary>Copies a temporary key for storage in the dictionary.</summary>
        /// <param name="alternate">The temporary key.</param>
        /// <returns>An independently owned stored key.</returns>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public SqlGroupCell[] Create(ReadOnlySpan<SqlGroupCell> alternate) => alternate.ToArray();
    }
}
