// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares the ordered components of a composite primary key by value.</summary>
/// <param name="Parts">Non-null key components in declaration order.</param>
internal readonly record struct SqlCompositeKey(object?[] Parts)
{
    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Equals(SqlCompositeKey other) =>
        Parts.AsSpan().SequenceEqual(other.Parts, EqualityComparer<object?>.Default);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (var part in Parts)
        {
            hash.Add(part);
        }

        return hash.ToHashCode();
    }
}
