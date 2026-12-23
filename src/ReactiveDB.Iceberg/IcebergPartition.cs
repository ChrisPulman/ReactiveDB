// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Identifies partition values within one partition specification.</summary>
internal readonly struct IcebergPartition : IEquatable<IcebergPartition>
{
    /// <summary>The specification identifier.</summary>
    private readonly long _specId;

    /// <summary>Owned values in ordinal field order.</summary>
    private readonly KeyValuePair<string, object?>[]? _values;

    /// <summary>Initializes a new instance of the <see cref="IcebergPartition"/> struct.</summary>
    /// <param name="specId">The partition specification identifier.</param>
    /// <param name="values">The scalar partition values, or null for an unpartitioned file.</param>
    internal IcebergPartition(long specId, IReadOnlyDictionary<string, object?>? values)
    {
        _specId = specId;
        if (values is null || values.Count == 0)
        {
            _values = null;
            return;
        }

        _values = new KeyValuePair<string, object?>[values.Count];
        var index = 0;
        foreach (var pair in values)
        {
            _values[index] = new(pair.Key, pair.Value is byte[] bytes ? (byte[])bytes.Clone() : pair.Value);
            index++;
        }

        Array.Sort(_values, static (left, right) => StringComparer.Ordinal.Compare(left.Key, right.Key));
    }

    /// <summary>Gets a value indicating whether this specification is unpartitioned.</summary>
    internal bool IsGlobal => _values is null;

    /// <inheritdoc/>
    public bool Equals(IcebergPartition other)
    {
        if (_specId != other._specId || _values?.Length != other._values?.Length)
        {
            return false;
        }

        if (_values is null)
        {
            return true;
        }

        for (var index = 0; index < _values.Length; index++)
        {
            var left = _values[index];
            var right = other._values![index];
            if (!StringComparer.Ordinal.Equals(left.Key, right.Key) || !ValuesEqual(left.Value, right.Value))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is IcebergPartition other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = _specId.GetHashCode();
        if (_values is not null)
        {
            foreach (var pair in _values)
            {
                hash = HashCode.Combine(hash, StringComparer.Ordinal.GetHashCode(pair.Key), ValueHashCode(pair.Value));
            }
        }

        return hash;
    }

    /// <summary>Compares scalar values, including binary values by content.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns>Whether the values are equal.</returns>
    private static bool ValuesEqual(object? left, object? right) =>
        left is byte[] bytes ? right is byte[] other && bytes.AsSpan().SequenceEqual(other) : Equals(left, right);

    /// <summary>Hashes a scalar using the same semantics as equality.</summary>
    /// <param name="value">The value to hash.</param>
    /// <returns>The scalar hash code.</returns>
    private static int ValueHashCode(object? value)
    {
        if (value is not byte[] bytes)
        {
            return value?.GetHashCode() ?? 0;
        }

        HashCode hash = default;
        hash.AddBytes(bytes);
        return hash.ToHashCode();
    }
}
