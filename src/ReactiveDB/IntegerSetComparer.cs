// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares integer keys by their ordered values without copying borrowed keys.</summary>
internal sealed class IntegerSetComparer : IEqualityComparer<long[]>, IAlternateEqualityComparer<ReadOnlySpan<long>, long[]>
{
    /// <summary>Initializes a new instance of the <see cref="IntegerSetComparer"/> class.</summary>
    private IntegerSetComparer()
    {
    }

    /// <summary>Gets the shared integer key comparer.</summary>
    internal static IntegerSetComparer Instance { get; } = new();

    /// <summary>Determines whether two stored keys contain the same ordered values.</summary>
    /// <param name="x">First key, or null.</param>
    /// <param name="y">Second key, or null.</param>
    /// <returns>Whether both keys are null or contain equal sequences.</returns>
    public bool Equals(long[]? x, long[]? y) => ReferenceEquals(x, y) || (x is not null && y is not null && x.AsSpan().SequenceEqual(y));

    /// <summary>Determines whether a borrowed key equals a stored key.</summary>
    /// <param name="alternate">Borrowed ordered values.</param>
    /// <param name="other">Stored key, or null.</param>
    /// <returns>Whether the stored key is non-null and contains the borrowed sequence.</returns>
    public bool Equals(ReadOnlySpan<long> alternate, long[]? other) => other is not null && alternate.SequenceEqual(other);

    /// <summary>Computes the hash code of a stored key.</summary>
    /// <param name="obj">Stored ordered values.</param>
    /// <returns>The sequence hash code.</returns>
    /// <exception cref="ArgumentNullException">The stored key is null.</exception>
    public int GetHashCode(long[] obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return GetHashCode(obj.AsSpan());
    }

    /// <summary>Computes the same hash code for a borrowed key as for its stored representation.</summary>
    /// <param name="alternate">Borrowed ordered values.</param>
    /// <returns>The sequence hash code.</returns>
    public int GetHashCode(ReadOnlySpan<long> alternate)
    {
        HashCode hash = default;
        foreach (var value in alternate)
        {
            hash.Add(value);
        }

        return hash.ToHashCode();
    }

    /// <summary>Copies a borrowed key into independently owned storage.</summary>
    /// <param name="alternate">Borrowed ordered values.</param>
    /// <returns>An owned array containing the ordered values.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public long[] Create(ReadOnlySpan<long> alternate) => alternate.ToArray();
}
