// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Selects indexed text columns for a restricted query.</summary>
internal sealed partial record SqlFtsDefinition
{
    /// <summary>Restricts a search to indexed text columns in index declaration order.</summary>
    /// <param name="layout">Source table layout.</param>
    /// <param name="fields">Comma-separated column names.</param>
    /// <returns>The original definition for all fields, or a restricted definition.</returns>
    /// <exception cref="FormatException">A field is empty, repeated, or not an indexed text column.</exception>
    internal SqlFtsDefinition SelectFields(SqlLayout layout, string fields)
    {
        var key = layout.Selectors.IndexOf(Key);
        var indexed = ResolveFields(layout, key);
        var selected = new HashSet<int>();
        foreach (var field in fields.Split(',', StringSplitOptions.TrimEntries))
        {
            var position = layout.Selectors.IndexOf(field);
            if (field.Length == 0 || position < 0 || position == key || !indexed.Contains(position) || !selected.Add(position))
            {
                throw new FormatException("Expected distinct indexed full-text columns.");
            }
        }

        if (selected.Count == indexed.Count)
        {
            return this;
        }

        var names = new List<string>(selected.Count);
        foreach (var position in indexed)
        {
            if (selected.Contains(position))
            {
                names.Add(layout.Columns[position].Name);
            }
        }

        return this with { Fields = names.ToArray() };
    }
}
