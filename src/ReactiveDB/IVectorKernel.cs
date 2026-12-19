// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Statically dispatched typed kernels shared by scalar and vectorized operators.</summary>
/// <typeparam name="T">Element type.</typeparam>
internal interface IVectorKernel<T>
    where T : unmanaged, INumber<T>
{
    /// <summary>Orders two non-null values under SQL ordering.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>Negative, zero or positive relative order.</returns>
    static abstract int Order(T left, T right);

    /// <summary>Sets one bit per matching non-null lane of contiguous values.</summary>
    /// <param name="values">Contiguous values.</param>
    /// <param name="validity">Lane validity bits, or empty when every lane is valid.</param>
    /// <param name="comparison">Validated comparison.</param>
    /// <param name="constant">Right operand.</param>
    /// <param name="matches">Destination bits covering every lane; cleared first.</param>
    static abstract void Compare(ReadOnlySpan<T> values, ReadOnlySpan<ulong> validity, VectorComparison comparison, T constant, Span<ulong> matches);
}
