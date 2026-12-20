// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;

namespace ReactiveDB;

/// <summary>An ordered, immutable tuple with unnamed fields.</summary>
/// <param name="values">Owned tuple values.</param>
internal sealed class SqlTuple(object?[] values) : IReadOnlyList<object?>
{
    /// <inheritdoc/>
    public int Count => values.Length;

    /// <inheritdoc/>
    public object? this[int index] => values[index];

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IEnumerator<object?> GetEnumerator() => ((IEnumerable<object?>)values).GetEnumerator();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SqlTuple other && SqlKeyComparer.Equal(this, other, 0);

    /// <inheritdoc/>
    public override int GetHashCode() => SqlKeyComparer.Hash(this, 0);

    /// <summary>Reads a one-based SQL tuple position.</summary>
    /// <param name="position">Position or SQL null.</param>
    /// <returns>Field or null.</returns>
    /// <exception cref="FormatException">The position is outside the tuple.</exception>
    internal object? At(object? position)
    {
        if (position is null)
        {
            return null;
        }

        var index = Convert.ToInt64(position, CultureInfo.InvariantCulture);
        return index < 1 || index > values.Length ? throw new FormatException("Tuple position is out of range.") : values[(int)index - 1];
    }
}
