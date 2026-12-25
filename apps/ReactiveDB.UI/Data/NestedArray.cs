// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Converts arrays with several dimensions, which some providers return, to lists of lists.</summary>
internal static class NestedArray
{
    /// <summary>Copies an array.</summary>
    /// <param name="array">Array with any number of dimensions.</param>
    /// <returns>Nested lists with the same elements.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object?[] From(Array array) => From(array, new int[array.Rank], 0);

    /// <summary>Copies one dimension.</summary>
    /// <param name="array">Source.</param>
    /// <param name="position">Indexes of the outer dimensions.</param>
    /// <param name="dimension">Dimension to copy.</param>
    /// <returns>Its elements.</returns>
    private static object?[] From(Array array, int[] position, int dimension)
    {
        var result = new object?[array.GetLength(dimension)];
        for (var index = 0; index < result.Length; index++)
        {
            position[dimension] = array.GetLowerBound(dimension) + index;
            result[index] = dimension == array.Rank - 1 ? array.GetValue(position) : From(array, position, dimension + 1);
        }

        return result;
    }
}
