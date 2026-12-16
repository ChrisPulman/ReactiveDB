// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Owns validated fields and compares nested SQL values by content.</summary>
/// <param name="fields">Owned fields in declaration order.</param>
internal sealed class SqlStructValue(Dictionary<string, object?> fields) : ReadOnlyDictionary<string, object?>(fields), IComparable
{
    /// <inheritdoc/>
    int IComparable.CompareTo(object? obj)
    {
        if (obj is not SqlStructValue other)
        {
            throw new ArgumentException("Expected a struct.", nameof(obj));
        }

        using var right = other.GetEnumerator();
        foreach (var pair in this)
        {
            if (!right.MoveNext())
            {
                return 1;
            }

            var order = StringComparer.OrdinalIgnoreCase.Compare(pair.Key, right.Current.Key);
            if (order != 0)
            {
                return order;
            }

            order = SqlComparison.Compare(pair.Value, right.Current.Value);
            if (order != 0)
            {
                return order;
            }
        }

        return Count.CompareTo(other.Count);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        if (obj is not SqlStructValue other || Count != other.Count)
        {
            return false;
        }

        using var right = other.GetEnumerator();
        foreach (var pair in this)
        {
            _ = right.MoveNext();
            if (!StringComparer.OrdinalIgnoreCase.Equals(pair.Key, right.Current.Key) || !SqlJoinKeys.Equal(pair.Value, right.Current.Value))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = default;
        foreach (var pair in this)
        {
            hash.Add(pair.Key, StringComparer.OrdinalIgnoreCase);
            hash.Add(SqlJoinKeys.Hash(pair.Value));
        }

        return hash.ToHashCode();
    }
}
