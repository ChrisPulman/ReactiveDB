// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Shared chunking, gathering and lane mask helpers for batch kernels.</summary>
internal static class VectorKernels
{
    /// <summary>Logical rows processed between cancellation checks.</summary>
    internal const int ChunkLength = 256;

    /// <summary>Validity words per chunk.</summary>
    internal const int ChunkWords = ChunkLength / VectorColumns.BitsPerWord;

    /// <summary>Largest dictionary evaluated once per entry by the vectorized filter.</summary>
    internal const int DictionaryFilterLimit = 4096;

    /// <summary>Single-bit lane selectors for up to eight 64-bit lanes.</summary>
    private static readonly long[] LaneBitValues = [1, 2, 4, 8, 16, 32, 64, 128];

    /// <summary>Gets the selectors for the active vector width.</summary>
    internal static Vector<long> LaneBits => new(LaneBitValues);

    /// <summary>Gets the bits covering one full vector of 64-bit lanes.</summary>
    internal static ulong FullLanes => (1UL << Vector<long>.Count) - 1;

    /// <summary>Validates a comparison and destination before filtering.</summary>
    /// <param name="comparison">Requested comparison.</param>
    /// <param name="count">Logical row count.</param>
    /// <param name="destination">Destination for selected physical indices.</param>
    /// <exception cref="ArgumentOutOfRangeException">The comparison is unknown.</exception>
    /// <exception cref="ArgumentException">The destination is too short.</exception>
    internal static void CheckFilter(VectorComparison comparison, int count, Span<int> destination)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)comparison, (uint)VectorComparison.GreaterOrEqual, nameof(comparison));
        if (destination.Length < count)
        {
            throw new ArgumentException("The destination must hold every logical row.", nameof(destination));
        }
    }

    /// <summary>Gets which relative orders satisfy a comparison.</summary>
    /// <param name="comparison">Validated comparison.</param>
    /// <returns>Whether less, equal and greater orders match.</returns>
    internal static (bool Less, bool Equal, bool Greater) Wants(VectorComparison comparison) =>
        (comparison is VectorComparison.NotEqual or VectorComparison.Less or VectorComparison.LessOrEqual,
         comparison is VectorComparison.Equal or VectorComparison.LessOrEqual or VectorComparison.GreaterOrEqual,
         comparison is VectorComparison.NotEqual or VectorComparison.Greater or VectorComparison.GreaterOrEqual);

    /// <summary>Evaluates a comparison from a relative order.</summary>
    /// <param name="order">Relative order of the value and constant.</param>
    /// <param name="comparison">Validated comparison.</param>
    /// <returns>Whether the row matches.</returns>
    internal static bool Matches(int order, VectorComparison comparison)
    {
        var (less, equal, greater) = Wants(comparison);
        if (order < 0)
        {
            return less;
        }

        return order == 0 ? equal : greater;
    }

    /// <summary>Combines lane comparison masks into the requested comparison.</summary>
    /// <param name="less">Lanes ordered before the constant.</param>
    /// <param name="equal">Lanes equal to the constant.</param>
    /// <param name="comparison">Validated comparison.</param>
    /// <returns>Most significant bits of the matching lanes.</returns>
    internal static ulong Select(Vector<long> less, Vector<long> equal, VectorComparison comparison)
    {
        var (wantLess, wantEqual, wantGreater) = Wants(comparison);
        var result = (wantLess ? less : Vector<long>.Zero) | (wantEqual ? equal : Vector<long>.Zero) | (wantGreater ? ~(less | equal) : Vector<long>.Zero);
        return Bits(result);
    }

    /// <summary>Packs an all-bits or zero lane mask into one bit per lane.</summary>
    /// <param name="mask">Lane mask.</param>
    /// <returns>Lane bits.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ulong Bits(Vector<long> mask) => (ulong)Vector.Sum(mask & LaneBits);

    /// <summary>Reads the validity bits of one vector of lanes.</summary>
    /// <param name="validity">Validity words, or empty when every lane is valid.</param>
    /// <param name="lane">First lane, aligned to the vector width.</param>
    /// <returns>Bits for the vector's lanes.</returns>
    internal static ulong LaneValidity(ReadOnlySpan<ulong> validity, int lane) => validity.IsEmpty
        ? FullLanes
        : (validity[lane / VectorColumns.BitsPerWord] >> (lane % VectorColumns.BitsPerWord)) & FullLanes;

    /// <summary>Determines whether one lane is valid.</summary>
    /// <param name="validity">Validity words, or empty when every lane is valid.</param>
    /// <param name="lane">Lane index.</param>
    /// <returns><see langword="true"/> for a valid lane.</returns>
    internal static bool IsValid(ReadOnlySpan<ulong> validity, int lane) =>
        validity.IsEmpty || (validity[lane / VectorColumns.BitsPerWord] & (1UL << (lane % VectorColumns.BitsPerWord))) != 0;

    /// <summary>Expands lane bits into an all-bits lane mask.</summary>
    /// <param name="bits">Lane bits.</param>
    /// <returns>Lane mask.</returns>
    internal static Vector<long> Mask(ulong bits)
    {
        var selectors = LaneBits;
        return Vector.Equals(new Vector<long>((long)bits) & selectors, selectors);
    }

    /// <summary>Sets a single match bit.</summary>
    /// <param name="matches">Destination bits.</param>
    /// <param name="lane">Lane index.</param>
    internal static void Set(Span<ulong> matches, int lane) =>
        matches[lane / VectorColumns.BitsPerWord] |= 1UL << (lane % VectorColumns.BitsPerWord);

    /// <summary>Copies logical rows into contiguous lanes with validity bits.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="batch">Source batch.</param>
    /// <param name="start">First logical row.</param>
    /// <param name="values">Destination lanes; null lanes hold zero.</param>
    /// <param name="validity">Destination validity words.</param>
    /// <returns>Number of gathered lanes.</returns>
    internal static int Gather<T>(in VectorBatch<T> batch, int start, Span<T> values, Span<ulong> validity)
        where T : unmanaged, INumber<T>
    {
        var length = Math.Min(values.Length, batch.Count - start);
        validity.Clear();
        for (var lane = 0; lane < length; lane++)
        {
            if (batch.TryRead(start + lane, out var value))
            {
                Set(validity, lane);
            }

            values[lane] = value;
        }

        return length;
    }

    /// <summary>Writes the physical indices of matching lanes in logical order.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="batch">Source batch.</param>
    /// <param name="start">Logical row of lane zero.</param>
    /// <param name="matches">Match bits.</param>
    /// <param name="destination">Selected physical indices.</param>
    /// <param name="written">Indices already written.</param>
    /// <returns>Total indices written.</returns>
    internal static int Emit<T>(in VectorBatch<T> batch, int start, ReadOnlySpan<ulong> matches, Span<int> destination, int written)
        where T : unmanaged, INumber<T>
    {
        for (var word = 0; word < matches.Length; word++)
        {
            var bits = matches[word];
            while (bits != 0)
            {
                destination[written] = batch.Physical(start + (word * VectorColumns.BitsPerWord) + BitOperations.TrailingZeroCount(bits));
                written++;
                bits &= bits - 1;
            }
        }

        return written;
    }
}
