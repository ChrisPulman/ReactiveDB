// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Key values of one row, compared by content so that they can index a dictionary.</summary>
internal readonly struct RowKey : IEquatable<RowKey>
{
    /// <summary>Precomputed hash.</summary>
    private readonly int _hash;

    /// <summary>Initializes a new instance of the <see cref="RowKey"/> struct.</summary>
    /// <param name="values">Key values in key order, owned by the key.</param>
    internal RowKey(object?[] values)
    {
        Values = values;
        var hash = default(HashCode);
        foreach (var value in values)
        {
            hash.Add(ValueComparer.Hash(value));
        }

        _hash = hash.ToHashCode();
    }

    /// <summary>Gets the key values in key order.</summary>
    internal object?[] Values { get; }

    /// <inheritdoc/>
    public bool Equals(RowKey other) => _hash == other._hash && Values.Length == other.Values.Length && ValueComparer.SameRow(Values, other.Values, Values.Length);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is RowKey other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;

    /// <summary>Creates the identity of a new row, which has no key before it is stored.</summary>
    /// <returns>A key that no other row has.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static RowKey Create() => new([new()]);

    /// <summary>Reads the key of a row.</summary>
    /// <param name="row">Row values in the column order of the table.</param>
    /// <param name="ordinals">Positions of the key columns.</param>
    /// <returns>The key.</returns>
    internal static RowKey Of(object?[] row, int[] ordinals)
    {
        var values = new object?[ordinals.Length];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = ValueComparer.At(row, ordinals[index]);
        }

        return new(values);
    }

    /// <summary>Reports whether a row has this key, without creating the key of the row.</summary>
    /// <param name="row">Row values in the column order of the table.</param>
    /// <param name="ordinals">Positions of the key columns.</param>
    /// <returns>Whether it is the row that the key identifies.</returns>
    internal bool IsOf(object?[] row, int[] ordinals)
    {
        for (var index = 0; index < ordinals.Length; index++)
        {
            if (!ValueComparer.Same(Values[index], ValueComparer.At(row, ordinals[index])))
            {
                return false;
            }
        }

        return ordinals.Length == Values.Length;
    }
}
