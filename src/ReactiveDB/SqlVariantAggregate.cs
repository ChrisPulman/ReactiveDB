// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds immutable variant collection reductions through list accumulation.</summary>
internal static class SqlVariantAggregate
{
    /// <summary>Identifies variant collection aggregate expressions.</summary>
    /// <param name="expression">Function name or call.</param>
    /// <returns>Whether variant finalization applies.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Supports(string expression) => expression.StartsWith("VARIANT_GROUP_", StringComparison.OrdinalIgnoreCase);

    /// <summary>Wraps a grouped result with its variant finalizer.</summary>
    /// <param name="expression">Aggregate call.</param>
    /// <param name="read">List result reader.</param>
    /// <returns>Final result reader.</returns>
    internal static Func<object?[], object?> Wrap(string expression, Func<object?[], object?> read)
    {
        if (!Supports(expression))
        {
            return SqlJsonAggregate.Wrap(expression, read);
        }

        var finish = Finalizer(expression);
        return values => finish(read(values));
    }

    /// <summary>Freezes each observation before distinct comparison and accumulation.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="first">Array element or object key reader.</param>
    /// <param name="second">Object value reader, or null for arrays.</param>
    /// <param name="distinct">Whether structural comparisons are needed before finalization.</param>
    /// <returns>Observation reader.</returns>
    internal static Func<T, object?> Reader<T>(Func<T, object?> first, Func<T, object?>? second, bool distinct)
    {
        if (second is null)
        {
            return distinct ? row => Variant.Create(first(row)) : first;
        }

        return row => new Entry(
            first(row) is { } key ? SqlMath.Text(key)! : throw new FormatException("VARIANT aggregate keys cannot be null."),
            Variant.FromFrozen(SqlVariantFreeze.Copy(second(row), 1)));
    }

    /// <summary>Creates a collection finalizer shared by grouped and window reductions.</summary>
    /// <param name="expression">Aggregate name or call.</param>
    /// <returns>Finalizer preserving SQL null for empty input.</returns>
    /// <exception cref="FormatException">An object key occurs more than once.</exception>
    internal static Func<object?, object?> Finalizer(string expression)
    {
        if (expression.StartsWith("VARIANT_GROUP_ARRAY", StringComparison.OrdinalIgnoreCase))
        {
            return static value => value is null ? null : Variant.Create(value);
        }

        return static value =>
        {
            if (value is null)
            {
                return null;
            }

            var result = new SortedDictionary<string, object?>(StringComparer.Ordinal);
            foreach (var item in (System.Collections.IEnumerable)value)
            {
                var pair = (Entry)item!;
                if (!result.TryAdd(pair.Key, pair.Value.Value))
                {
                    throw new FormatException("VARIANT aggregate keys must be unique.");
                }
            }

            return Variant.FromFrozen(new System.Collections.ObjectModel.ReadOnlyDictionary<string, object?>(result));
        };
    }

    /// <summary>One immutable key-value observation for pairwise distinctness.</summary>
    /// <param name="Key">Ordinal object key.</param>
    /// <param name="Value">Frozen child.</param>
    private sealed record Entry(string Key, Variant Value);
}
