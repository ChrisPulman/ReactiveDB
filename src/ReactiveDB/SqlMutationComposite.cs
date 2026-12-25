// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Indexes borrowed source rows and reuses one target probe per sequential statement.</summary>
/// <typeparam name="T">Destination row.</typeparam>
/// <param name="parts">Ordered target readers, source names and null policies.</param>
internal sealed class SqlMutationComposite<T>((Func<T, object?> Read, string Field, bool Safe)[] parts) : IEqualityComparer<object>
{
    /// <summary>Temporary tuple used only by synchronous dictionary probes.</summary>
    private readonly object?[] _probe = new object?[parts.Length];

    /// <summary>Checks ordinary equality components before retaining the original source row.</summary>
    /// <param name="row">Source snapshot row.</param>
    /// <returns>The row or null when it cannot match.</returns>
    internal object? Source(Row row)
    {
        foreach (var part in parts)
        {
            if (!part.Safe && row[part.Field] is null)
            {
                return null;
            }
        }

        return row;
    }

    /// <summary>Reads each target component once and rejects unknown ordinary comparisons.</summary>
    /// <param name="target">Original target row.</param>
    /// <returns>Reusable probe or null when no match is possible.</returns>
    internal object? Probe(T target)
    {
        for (var index = 0; index < parts.Length; index++)
        {
            var part = parts[index];
            var value = part.Read(target);
            if (value is null && !part.Safe)
            {
                return null;
            }

            _probe[index] = value;
        }

        return _probe;
    }

    /// <inheritdoc/>
    bool IEqualityComparer<object>.Equals(object? x, object? y)
    {
        for (var index = 0; index < parts.Length; index++)
        {
            if (!SqlJoinKeys.Equal(Read(x!, index), Read(y!, index)))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    int IEqualityComparer<object>.GetHashCode(object obj)
    {
        var hash = default(HashCode);
        for (var index = 0; index < parts.Length; index++)
        {
            hash.Add(SqlJoinKeys.Hash(Read(obj, index)));
        }

        return hash.ToHashCode();
    }

    /// <summary>Reads the corresponding component on either side of a lookup.</summary>
    /// <param name="key">Source row or temporary probe.</param>
    /// <param name="index">Component position.</param>
    /// <returns>SQL value.</returns>
    private object? Read(object key, int index) => ReferenceEquals(key, _probe) ? _probe[index] : ((Row)key)[parts[index].Field];
}
