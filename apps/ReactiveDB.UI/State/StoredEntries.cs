// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Repairs lists from files that a person or another version can have changed.</summary>
internal static class StoredEntries
{
    /// <summary>Leaves out entries that lack a needed value. The others stay, because one mistake must not cost the whole list.</summary>
    /// <typeparam name="T">Type of the entries.</typeparam>
    /// <param name="entries">List from the file, which can be missing and can hold empty entries.</param>
    /// <param name="isComplete">Checks one entry.</param>
    /// <returns>The complete entries.</returns>
    internal static List<T> Complete<T>(IReadOnlyList<T?>? entries, Predicate<T> isComplete)
        where T : class
    {
        var complete = new List<T>(entries?.Count ?? 0);
        foreach (var entry in entries ?? [])
        {
            if (entry is not null && isComplete(entry))
            {
                complete.Add(entry);
            }
        }

        return complete;
    }
}
