// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares pair operands in the shared SQL numeric domain without boxing.</summary>
internal static class SqlPairNumber
{
    /// <summary>Compares floating operands with nonfinite ordering.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Relative numeric order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Compare(double left, double right) => DoubleVectorKernel.Order(left, right);

    /// <summary>Compares an exact integer with a floating operand.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Relative numeric order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Compare(long left, double right) => -SqlRealNumber.Compare(right, left);

    /// <summary>Compares a floating operand with an exact integer.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <returns>Relative numeric order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Compare(double left, long right) => SqlRealNumber.Compare(left, right);
}
