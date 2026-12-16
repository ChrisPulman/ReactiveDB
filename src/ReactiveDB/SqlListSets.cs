// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Evaluates list set predicates and distinct intersections.</summary>
internal static class SqlListSets
{
    /// <summary>Shared structural and numeric key equality.</summary>
    private static readonly SqlJoinKeys Keys = new([], false);

    /// <summary>Checks for common values or containment of all requested values.</summary>
    /// <param name="availableValues">Available values.</param>
    /// <param name="requiredValues">Requested values.</param>
    /// <param name="all">Require every non-null requested value.</param>
    /// <returns>Predicate or null.</returns>
    internal static bool? Has(object? availableValues, object? requiredValues, bool all)
    {
        if (availableValues is null || requiredValues is null)
        {
            return null;
        }

        var source = SqlList.List(availableValues);
        var requested = SqlList.List(requiredValues);
        if (requested.Count < source.Count)
        {
            return Probe(source, Collect(requested), all);
        }

        var available = Collect(source);
        for (var i = 0; i < requested.Count; i++)
        {
            if (requested[i] is { } value && available.Contains(value) != all)
            {
                return !all;
            }
        }

        return all;
    }

    /// <summary>Returns common non-null values in left encounter order.</summary>
    /// <param name="left">Values to retain.</param>
    /// <param name="right">Values to match.</param>
    /// <returns>Read-only intersection or null for a null left operand.</returns>
    internal static ReadOnlyCollection<object?>? Intersect(object? left, object? right)
    {
        if (left is null)
        {
            return null;
        }

        var source = SqlList.List(left);
        var available = right is null ? new HashSet<object>(Keys) : Collect(SqlList.List(right));
        var result = new List<object?>();
        for (var i = 0; i < source.Count; i++)
        {
            if (source[i] is { } value && available.Remove(value))
            {
                result.Add(value);
            }
        }

        return result.AsReadOnly();
    }

    /// <summary>Scans the larger source until the smaller request is satisfied.</summary>
    /// <param name="source">Available elements.</param>
    /// <param name="remaining">Distinct required elements.</param>
    /// <param name="all">Require all requested elements.</param>
    /// <returns>Whether the request is satisfied.</returns>
    private static bool Probe(IList source, HashSet<object> remaining, bool all)
    {
        for (var i = 0; i < source.Count && remaining.Count != 0; i++)
        {
            if (source[i] is { } value && remaining.Remove(value) && !all)
            {
                return true;
            }
        }

        return all && remaining.Count == 0;
    }

    /// <summary>Hashes non-null list values.</summary>
    /// <param name="source">Input.</param>
    /// <returns>Distinct keys.</returns>
    private static HashSet<object> Collect(IList source)
    {
        var result = new HashSet<object>(Keys);
        for (var i = 0; i < source.Count; i++)
        {
            if (source[i] is { } value)
            {
                _ = result.Add(value);
            }
        }

        return result;
    }
}
