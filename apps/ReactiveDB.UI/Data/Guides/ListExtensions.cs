// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Changes copies of lists, so that earlier steps of a question stay as they were.</summary>
internal static class ListExtensions
{
    /// <summary>Changes copies of a list.</summary>
    /// <typeparam name="T">Entry type.</typeparam>
    /// <param name="items">Entries.</param>
    extension<T>(IReadOnlyList<T> items)
    {
        /// <summary>Copies a list without one entry.</summary>
        /// <param name="index">Position.</param>
        /// <returns>The remaining entries.</returns>
        internal IReadOnlyList<T> Without(int index)
        {
            var result = new List<T>(items);
            result.RemoveAt(index);
            return result;
        }

        /// <summary>Copies a list with one more or one other entry.</summary>
        /// <param name="index">Position, or -1 to add the entry.</param>
        /// <param name="item">Entry.</param>
        /// <returns>The changed entries.</returns>
        internal IReadOnlyList<T> Put(int index, T item)
        {
            var result = new List<T>(items);
            if (index < 0)
            {
                result.Add(item);
            }
            else
            {
                result[index] = item;
            }

            return result;
        }
    }
}
