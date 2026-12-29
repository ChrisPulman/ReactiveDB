// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares and hashes nullable raw double keys using SQL numeric grouping semantics.</summary>
internal static class SqlDoubleGroupKey
{
    /// <summary>Determines whether two nullable floating keys belong to the same group.</summary>
    /// <param name="first">First nullable IEEE representation.</param>
    /// <param name="second">Second nullable IEEE representation.</param>
    /// <returns>Whether the keys are peers.</returns>
    internal static bool Equal(long? first, long? second)
    {
        if (first == second)
        {
            return true;
        }

        // Different bits are peers only for signed zeros and NaN payloads.
        return first.HasValue && second.HasValue
            && DoubleVectorKernel.Order(BitConverter.Int64BitsToDouble(first.Value), BitConverter.Int64BitsToDouble(second.Value)) == 0;
    }

    /// <summary>Hashes a nullable floating key.</summary>
    /// <param name="bits">Nullable IEEE representation.</param>
    /// <returns>A hash shared by both zeros and by all NaN values.</returns>
    internal static int Hash(long? bits) => bits.HasValue ? BitConverter.Int64BitsToDouble(bits.Value).GetHashCode() : 0;
}
