// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Copies list elements by position or Boolean mask.</summary>
internal static class SqlListPick
{
    /// <summary>Selects one-based positions, preserving duplicates and missing values.</summary>
    /// <param name="source">Source list.</param>
    /// <param name="selection">Index list.</param>
    /// <returns>Read-only selection or null.</returns>
    /// <exception cref="FormatException">Null index element.</exception>
    internal static ReadOnlyCollection<object?>? Select(object? source, object? selection)
    {
        if (source is null || selection is null)
        {
            return null;
        }

        var list = SqlList.List(source);
        var indices = SqlList.List(selection);
        var result = new object?[indices.Count];
        for (var i = 0; i < indices.Count; i++)
        {
            var item = indices[i] ?? throw new FormatException("Selection elements must not be null.");
            var index = Convert.ToInt64(item, CultureInfo.InvariantCulture);
            result[i] = index > 0 && index <= list.Count ? list[(int)index - 1] : null;
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Selects elements at true mask positions.</summary>
    /// <param name="source">Source list.</param>
    /// <param name="selection">Boolean mask.</param>
    /// <returns>Read-only selection or null.</returns>
    /// <exception cref="FormatException">Mask element is not a non-null Boolean.</exception>
    internal static ReadOnlyCollection<object?>? Where(object? source, object? selection)
    {
        if (source is null || selection is null)
        {
            return null;
        }

        var list = SqlList.List(source);
        var mask = SqlList.List(selection);
        var typed = mask as bool[];
        var result = new List<object?>();
        for (var i = 0; i < mask.Count; i++)
        {
            var include = typed is not null ? typed[i] : mask[i] as bool? ?? throw new FormatException("Mask elements must be non-null Boolean values.");
            if (include)
            {
                result.Add(i < list.Count ? list[i] : null);
            }
        }

        return result.AsReadOnly();
    }
}
