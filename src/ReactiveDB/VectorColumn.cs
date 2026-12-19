// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>A borrowed typed column in one of several physical encodings.</summary>
/// <typeparam name="T">Element type.</typeparam>
/// <param name="Encoding">Physical layout.</param>
/// <param name="Values">Flat values or dictionary entries.</param>
/// <param name="Codes">Dictionary codes per physical row.</param>
/// <param name="Validity">Optional per-row validity bitset for flat and dictionary columns.</param>
/// <param name="Length">Number of physical rows.</param>
/// <param name="Start">Constant value or first sequence term.</param>
/// <param name="Step">Sequence step.</param>
/// <param name="NullConstant">Whether a constant column is entirely null.</param>
internal readonly record struct VectorColumn<T>(
    VectorEncoding Encoding,
    ReadOnlyMemory<T> Values,
    ReadOnlyMemory<int> Codes,
    ReadOnlyMemory<ulong>? Validity,
    int Length,
    T Start,
    T Step,
    bool NullConstant)
    where T : unmanaged, INumber<T>
{
    /// <summary>Determines whether a physical row holds a value.</summary>
    /// <param name="physical">Physical row index.</param>
    /// <returns><see langword="true"/> for a non-null row.</returns>
    internal bool IsValid(int physical) => Encoding == VectorEncoding.Constant
        ? !NullConstant
        : Validity is not { } mask || (mask.Span[physical / VectorColumns.BitsPerWord] & (1UL << (physical % VectorColumns.BitsPerWord))) != 0;

    /// <summary>Reads the stored value of a non-null physical row.</summary>
    /// <param name="physical">Physical row index.</param>
    /// <returns>The logical value.</returns>
    internal T Value(int physical) => Encoding switch
    {
        VectorEncoding.Flat => Values.Span[physical],
        VectorEncoding.Constant => Start,
        VectorEncoding.Dictionary => Values.Span[Codes.Span[physical]],
        _ => unchecked(Start + (T.CreateTruncating(physical) * Step)),
    };
}
