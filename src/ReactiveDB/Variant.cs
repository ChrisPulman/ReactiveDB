// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A detached scalar, object or array stored in a SQL VARIANT cell.</summary>
[System.Diagnostics.DebuggerDisplay("{Type,nq}")]
public sealed class Variant : IEquatable<Variant>
{
    /// <summary>Initializes a new instance of the <see cref="Variant"/> class.</summary>
    /// <param name="value">Already frozen value.</param>
    private Variant(object? value) => Value = value;

    /// <summary>Gets the immutable payload. Objects have ordinal string keys and arrays expose read-only elements.</summary>
    public object? Value { get; }

    /// <summary>Gets the stored value category, including VARIANT_NULL for a nested null.</summary>
    public string Type => SqlVariantTypes.Category(Value);

    /// <summary>Copies a supported SQL value and recursively detaches mutable containers.</summary>
    /// <param name="value">Scalar, list, string-keyed object or embedded null.</param>
    /// <returns>The immutable variant.</returns>
    public static Variant Create(object? value) => value as Variant ?? new(SqlVariantFreeze.Copy(value, 0));

    /// <inheritdoc/>
    public bool Equals(Variant? other) => other is not null && SqlVariantOrder.Compare(Value, other.Value) == 0;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is Variant other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => SqlVariantOrder.Hash(Value);

    /// <inheritdoc/>
    public override string ToString() => SqlVariantText.Render(Value);

    /// <summary>Projects a value that already belongs to an immutable tree.</summary>
    /// <param name="value">Frozen value.</param>
    /// <returns>The projected node.</returns>
    internal static Variant FromFrozen(object? value) => new(value);
}
