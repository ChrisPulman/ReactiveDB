// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>A borrowed column with an optional logical selection.</summary>
/// <typeparam name="T">Element type.</typeparam>
/// <remarks>Selections may repeat physical indices; every selected position is a logical row. The default value is an empty batch.</remarks>
internal readonly record struct VectorBatch<T>
    where T : unmanaged, INumber<T>
{
    /// <summary>Initializes a new instance of the <see cref="VectorBatch{T}"/> struct.</summary>
    /// <param name="column">Physical column.</param>
    /// <param name="selection">Optional physical indices in logical order.</param>
    /// <exception cref="ArgumentOutOfRangeException">A selected index is outside the column.</exception>
    internal VectorBatch(VectorColumn<T> column, ReadOnlyMemory<int>? selection)
    {
        if (selection is { } indices)
        {
            foreach (var index in indices.Span)
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index, nameof(selection));
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, column.Length, nameof(selection));
            }
        }

        Column = column;
        Selection = selection;
    }

    /// <summary>Gets the physical column.</summary>
    internal VectorColumn<T> Column { get; }

    /// <summary>Gets the optional logical selection.</summary>
    internal ReadOnlyMemory<int>? Selection { get; }

    /// <summary>Gets the number of logical rows, including null rows.</summary>
    internal int Count => Selection?.Length ?? Column.Length;

    /// <summary>Maps a logical row to its physical row.</summary>
    /// <param name="logical">Logical row index.</param>
    /// <returns>Physical row index.</returns>
    internal int Physical(int logical) => Selection is { } indices ? indices.Span[logical] : logical;

    /// <summary>Reads one logical row through the shared logical interface.</summary>
    /// <param name="logical">Logical row index.</param>
    /// <param name="value">The value of a non-null row.</param>
    /// <returns><see langword="true"/> for a non-null row.</returns>
    internal bool TryRead(int logical, out T value)
    {
        var physical = Physical(logical);
        if (!Column.IsValid(physical))
        {
            value = T.Zero;
            return false;
        }

        value = Column.Value(physical);
        return true;
    }
}
