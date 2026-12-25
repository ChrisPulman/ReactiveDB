// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Joins and searches the short lists inside definitions.</summary>
internal static class SqlList
{
    /// <summary>Separator between names.</summary>
    internal const string Comma = ", ";

    /// <summary>Formats and joins items.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="items">Items.</param>
    /// <param name="format">Formats one item.</param>
    /// <param name="separator">Text between items.</param>
    /// <returns>The joined text.</returns>
    internal static string Join<T>(IReadOnlyList<T> items, Func<T, string> format, string separator = Comma)
    {
        var parts = new string[items.Count];
        for (var index = 0; index < parts.Length; index++)
        {
            parts[index] = format(items[index]);
        }

        return string.Join(separator, parts);
    }

    /// <summary>Compares two lists of names in order.</summary>
    /// <param name="left">First list.</param>
    /// <param name="right">Second list.</param>
    /// <param name="comparer">Name comparison.</param>
    /// <returns>Whether both contain the same names in the same order.</returns>
    internal static bool Same(IReadOnlyList<string> left, IReadOnlyList<string> right, StringComparer comparer)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Count; index++)
        {
            if (!comparer.Equals(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reports whether a list contains a name.</summary>
    /// <param name="names">Names.</param>
    /// <param name="name">Name to find.</param>
    /// <param name="comparer">Name comparison.</param>
    /// <returns>Whether it is present.</returns>
    internal static bool Contains(IReadOnlyList<string> names, string name, StringComparer comparer) => IndexOf(names, name, comparer) >= 0;

    /// <summary>Reports whether a list contains an item.</summary>
    /// <typeparam name="T">Item type.</typeparam>
    /// <param name="items">Items.</param>
    /// <param name="item">Item to find.</param>
    /// <returns>Whether it is present.</returns>
    internal static bool Contains<T>(IReadOnlyList<T> items, T item)
    {
        foreach (var candidate in items)
        {
            if (EqualityComparer<T>.Default.Equals(candidate, item))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Finds a name.</summary>
    /// <param name="names">Names.</param>
    /// <param name="name">Name to find.</param>
    /// <param name="comparer">Name comparison.</param>
    /// <returns>Its position, or -1.</returns>
    internal static int IndexOf(IReadOnlyList<string> names, string name, StringComparer comparer)
    {
        for (var index = 0; index < names.Count; index++)
        {
            if (comparer.Equals(names[index], name))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Converts every item.</summary>
    /// <typeparam name="TSource">Item type.</typeparam>
    /// <typeparam name="TResult">Converted type.</typeparam>
    /// <param name="items">Items.</param>
    /// <param name="convert">Converts one item.</param>
    /// <returns>The converted items in the same order.</returns>
    internal static TResult[] Map<TSource, TResult>(IReadOnlyList<TSource> items, Func<TSource, TResult> convert)
    {
        var result = new TResult[items.Count];
        for (var index = 0; index < result.Length; index++)
        {
            result[index] = convert(items[index]);
        }

        return result;
    }
}
