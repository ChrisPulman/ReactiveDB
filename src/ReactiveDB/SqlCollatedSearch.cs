// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Searches lists for elements that are equal in a collation.</summary>
internal static class SqlCollatedSearch
{
    /// <summary>Binds a membership, position or containment test.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">List, and the element or list to find.</param>
    /// <returns>Bound search.</returns>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        var any = name.EndsWith("_ANY", StringComparison.Ordinal);
        var many = any || name.EndsWith("_ALL", StringComparison.Ordinal);
        var needle = SqlCollatedReader<T>.Of(args[1]);
        var compare = SqlTextPolicy.Combine(SqlCollatedReader<T>.Of(args[0]).Element(), many ? needle.Element() : needle).Compare(SqlComparison.Compare);
        if (many)
        {
            return SqlDeclaredReader<T>.Bind(
                row => args[0](row) is { } list && args[1](row) is { } items ? SqlComparison.Box(Has(SqlList.List(list), SqlList.List(items), any, compare)) : null,
                "BOOLEAN");
        }

        if (name.EndsWith("_POSITION", StringComparison.Ordinal) || name.EndsWith("_INDEXOF", StringComparison.Ordinal))
        {
            return SqlDeclaredReader<T>.Bind(row => args[0](row) is { } list && Find(SqlList.List(list), args[1](row), compare) is var index and >= 0 ? index + 1 : null, "INTEGER");
        }

        return SqlDeclaredReader<T>.Bind(row => args[0](row) is { } list && args[1](row) is { } item ? SqlComparison.Box(Find(SqlList.List(list), item, compare) >= 0) : null, "BOOLEAN");
    }

    /// <summary>Checks requested values that are not null.</summary>
    /// <param name="list">Available elements.</param>
    /// <param name="items">Requested elements.</param>
    /// <param name="any">Whether one match is enough.</param>
    /// <param name="compare">Collated comparison.</param>
    /// <returns>Whether the request is satisfied.</returns>
    private static bool Has(IList list, IList items, bool any, Comparison<object?> compare)
    {
        foreach (var item in items)
        {
            if (item is not null && Find(list, item, compare) >= 0 == any)
            {
                return any;
            }
        }

        return !any;
    }

    /// <summary>Finds the first equal element.</summary>
    /// <param name="list">Available elements.</param>
    /// <param name="item">Requested value.</param>
    /// <param name="compare">Collated comparison.</param>
    /// <returns>Zero-based position, or minus one.</returns>
    private static int Find(IList list, object? item, Comparison<object?> compare)
    {
        for (var index = 0; index < list.Count; index++)
        {
            if (compare(list[index], item) == 0)
            {
                return index;
            }
        }

        return -1;
    }
}
