// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Two SQL cells stored inline in a distinct aggregate set.</summary>
/// <param name="First">Value or associated argument.</param>
/// <param name="Second">Weight or ranking key.</param>
internal readonly record struct SqlReductionPair(object? First, object? Second)
{
    /// <inheritdoc/>
    public bool Equals(SqlReductionPair other) =>
        SqlKeyComparer.Equal(First, other.First, 0) && SqlKeyComparer.Equal(Second, other.Second, 0);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(SqlKeyComparer.Hash(First, 0), SqlKeyComparer.Hash(Second, 0));
}
