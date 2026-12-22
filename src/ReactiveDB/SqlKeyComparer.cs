// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Compares group keys component by component, treating nulls as peers.</summary>
/// <param name="collations">Optional collation per key position.</param>
internal sealed class SqlKeyComparer(SqlCollation?[]? collations = null) : IEqualityComparer<object?[]>
{
    /// <summary>Bound recursion for mapped lists, which may contain cycles.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Gets the shared stateless comparer.</summary>
    internal static SqlKeyComparer Instance { get; } = new();

    /// <inheritdoc/>
    public bool Equals(object?[]? x, object?[]? y)
    {
        // A bound key always has the same number of slots.
        for (var i = 0; i < x!.Length; i++)
        {
            if (!EqualAt(i, x[i], y![i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public int GetHashCode(object?[] obj)
    {
        HashCode hash = default;
        for (var i = 0; i < obj.Length; i++)
        {
            hash.Add(collations?[i] is { } policy && obj[i] is string text ? policy.GetHashCode(text) : Hash(obj[i], 0));
        }

        return hash.ToHashCode();
    }

    /// <summary>Uses the shared default comparer unless at least one key is collated.</summary>
    /// <param name="policies">Policies in key order.</param>
    /// <returns>Equality and matching hash comparer.</returns>
    internal static SqlKeyComparer WithCollations(SqlCollation?[] policies) =>
        Array.Exists(policies, static policy => policy is not null) ? new(policies) : Instance;

    /// <summary>Rejects cyclic or excessively nested list keys.</summary>
    /// <param name="depth">Nesting depth.</param>
    /// <exception cref="InvalidOperationException">List nesting exceeded the supported depth.</exception>
    internal static void CheckDepth(int depth)
    {
        if (depth >= MaximumDepth)
        {
            throw new InvalidOperationException("SQL group keys support up to 64 nested lists.");
        }
    }

    /// <summary>Compares nested SQL lists and normalizes numeric types.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <param name="depth">Current list nesting.</param>
    /// <returns>Whether both values belong to the same group.</returns>
    internal static bool Equal(object? left, object? right, int depth)
    {
        if (SqlComparison.TryBinary(left, out var bytes))
        {
            return SqlComparison.TryBinary(right, out var other) && bytes.SequenceEqual(other);
        }

        return !SqlComparison.TryBinary(right, out _)
            && (Tagged(left) || Tagged(right) ? EqualComposite(left, right, depth) : EqualSequence(left, right, depth));
    }

    /// <summary>Hashes nested list contents using the same scalar domain as joins.</summary>
    /// <param name="value">Group component.</param>
    /// <param name="depth">Current list nesting.</param>
    /// <returns>Content hash.</returns>
    internal static int Hash(object? value, int depth)
    {
        if (SqlComparison.TryBinary(value, out var bytes))
        {
            HashCode binaryHash = default;
            binaryHash.AddBytes(bytes);
            return binaryHash.ToHashCode();
        }

        if (value is SqlTuple tuple)
        {
            CheckDepth(depth);
            HashCode tupleHash = default;
            for (var i = 0; i < tuple.Count; i++)
            {
                tupleHash.Add(Hash(tuple[i], depth + 1));
            }

            return tupleHash.ToHashCode();
        }

        if (value is SqlUnion.Value union)
        {
            CheckDepth(depth);
            return HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(union.Label), Hash(union.Member, depth + 1));
        }

        if (value is not IList list || value is byte[])
        {
            return NumericHash(value);
        }

        CheckDepth(depth);
        HashCode hash = default;
        for (var i = 0; i < list.Count; i++)
        {
            hash.Add(Hash(list[i], depth + 1));
        }

        return hash.ToHashCode();
    }

    /// <summary>Compares remaining scalar values or recursively compares lists.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Whether the values belong to the same group.</returns>
    private static bool EqualSequence(object? left, object? right, int depth)
    {
        if (left is not IList first || left is byte[] || right is not IList second || right is byte[])
        {
            return EqualScalar(left, right);
        }

        CheckDepth(depth);
        var common = Math.Min(first.Count, second.Count);
        for (var i = 0; i < common; i++)
        {
            if (!Equal(first[i], second[i], depth + 1))
            {
                return false;
            }
        }

        return first.Count == second.Count;
    }

    /// <summary>Recognizes positional and tagged keys.</summary>
    /// <param name="value">Key component.</param>
    /// <returns>Whether the value has a composite wrapper.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Tagged(object? value) => value is SqlTuple or SqlUnion.Value;

    /// <summary>Compares corresponding fields without conflating a tuple with a list.</summary>
    /// <param name="left">First component.</param>
    /// <param name="right">Second component.</param>
    /// <param name="depth">Current nesting.</param>
    /// <returns>Whether both components have equal tags, shapes and values.</returns>
    private static bool EqualComposite(object? left, object? right, int depth)
    {
        CheckDepth(depth);
        return left is SqlUnion.Value || right is SqlUnion.Value
            ? left is SqlUnion.Value first && right is SqlUnion.Value second
                && StringComparer.OrdinalIgnoreCase.Equals(first.Label, second.Label)
                && Equal(first.Member, second.Member, depth + 1)
            : EqualTuple(left, right, depth);
    }

    /// <summary>Matches the arity and each tuple component.</summary>
    /// <param name="left">First key.</param>
    /// <param name="right">Second key.</param>
    /// <param name="depth">Active nesting.</param>
    /// <returns>Whether the keys have identical positions.</returns>
    private static bool EqualTuple(object? left, object? right, int depth)
    {
        if (left is not SqlTuple tuple || right is not SqlTuple other || tuple.Count != other.Count)
        {
            return false;
        }

        for (var i = 0; i < tuple.Count; i++)
        {
            if (!Equal(tuple[i], other[i], depth + 1))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Hashes ordinary numeric and scalar values.</summary>
    /// <param name="value">Scalar.</param>
    /// <returns>Hash.</returns>
    private static int NumericHash(object? value)
    {
        if (SqlExtendedTemporal.IsCalendar(value))
        {
            return SqlExtendedTemporal.Hash(value!);
        }

        return SqlComparison.IsNumber(value) ? SqlNumericKeys.Hash(value!) : value?.GetHashCode() ?? 0;
    }

    /// <summary>Uses the shared temporal and numeric comparison domains for scalar keys.</summary>
    /// <param name="left">First scalar.</param>
    /// <param name="right">Second scalar.</param>
    /// <returns>Whether both values are peers.</returns>
    private static bool EqualScalar(object? left, object? right)
    {
        if (SqlExtendedTemporal.IsCalendar(left) && SqlExtendedTemporal.IsCalendar(right))
        {
            return SqlExtendedTemporal.Aware(left!) == SqlExtendedTemporal.Aware(right!) && SqlExtendedTemporal.Compare(left!, right!) == 0;
        }

        return SqlComparison.IsNumber(left) && SqlComparison.IsNumber(right)
            ? SqlComparison.Compare(left, right) == 0
            : object.Equals(SqlComparison.PromoteDate(left), SqlComparison.PromoteDate(right));
    }

    /// <summary>Applies an explicit text policy to this position only.</summary>
    /// <param name="index">Key position.</param>
    /// <param name="left">First component.</param>
    /// <param name="right">Second component.</param>
    /// <returns>Whether the two components are peers.</returns>
    private bool EqualAt(int index, object? left, object? right) =>
        collations?[index] is { } policy && left is string a && right is string b ? policy.Equals(a, b) : Equal(left, right, 0);
}
