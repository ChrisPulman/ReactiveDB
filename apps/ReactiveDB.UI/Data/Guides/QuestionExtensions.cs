// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Changes questions so that all of their parts still fit together.</summary>
internal static class QuestionExtensions
{
    /// <summary>Changes the parts of a question.</summary>
    /// <param name="question">Question.</param>
    extension(Question question)
    {
        /// <summary>Removes a table with everything that depends on it.</summary>
        /// <param name="alias">Name of the table within the question.</param>
        /// <returns>The changed question.</returns>
        internal Question RemoveTable(string alias)
        {
            var removed = new HashSet<string>(StringComparer.Ordinal) { alias };
            var tables = new List<QuestionTable>(question.Tables.Count);
            foreach (var table in question.Tables)
            {
                // Tables follow the ones they are linked to, so one pass finds every dependent table.
                var links = Without(table.Links, link => removed.Contains(link.Left.Table));
                if (removed.Contains(table.Alias) || (table.Links.Count != 0 && links.Count == 0))
                {
                    _ = removed.Add(table.Alias);
                    continue;
                }

                tables.Add(table with { Links = links });
            }

            var result = question with
            {
                Tables = tables,
                Filters = Without(question.Filters, filter => filter.Column is { } column && removed.Contains(column.Table)),
            };
            for (var index = result.Fields.Count - 1; index >= 0; index--)
            {
                if (UsesAny(result.Fields[index], removed))
                {
                    result = result.RemoveField(index);
                }
            }

            return tables.Count == 0 ? new([]) : result;
        }

        /// <summary>Removes a column of the answer with its conditions and sort keys.</summary>
        /// <param name="index">Position.</param>
        /// <returns>The changed question.</returns>
        internal Question RemoveField(int index)
        {
            var label = question.Fields[index].Label;
            return question with
            {
                Fields = question.Fields.Without(index),
                Filters = Without(question.Filters, filter => filter.Label == label),
                Sorts = Without(question.Sorts, sort => sort.Label == label),
            };
        }

        /// <summary>Adds or replaces a column of the answer. Conditions and sort keys follow a new name.</summary>
        /// <param name="index">Position, or -1 to add it.</param>
        /// <param name="field">Column of the answer.</param>
        /// <returns>The changed question.</returns>
        internal Question PutField(int index, QuestionField field)
        {
            if (index < 0)
            {
                return question with { Fields = [.. question.Fields, field] };
            }

            var label = question.Fields[index].Label;
            var filters = new List<QuestionFilter>(question.Filters.Count);
            foreach (var filter in question.Filters)
            {
                filters.Add(filter.Label == label ? filter with { Label = field.Label } : filter);
            }

            var sorts = new List<QuestionSort>(question.Sorts.Count);
            foreach (var sort in question.Sorts)
            {
                sorts.Add(sort.Label == label ? sort with { Label = field.Label } : sort);
            }

            return question with { Fields = question.Fields.Put(index, field), Filters = filters, Sorts = sorts };
        }

        /// <summary>Exchanges a column of the answer with the one before it.</summary>
        /// <param name="index">Position, which is not the first.</param>
        /// <returns>The changed question.</returns>
        internal Question RaiseField(int index)
        {
            var fields = new List<QuestionField>(question.Fields);
            (fields[index - 1], fields[index]) = (fields[index], fields[index - 1]);
            return question with { Fields = fields };
        }
    }

    /// <summary>Copies a list without the entries that meet a condition.</summary>
    /// <typeparam name="T">Entry type.</typeparam>
    /// <param name="items">Entries.</param>
    /// <param name="removes">Tells which entries to leave out.</param>
    /// <returns>The remaining entries.</returns>
    private static List<T> Without<T>(IReadOnlyList<T> items, Predicate<T> removes)
    {
        var result = new List<T>(items);
        _ = result.RemoveAll(removes);
        return result;
    }

    /// <summary>Reports whether a column of the answer reads one of some tables. A formula could read any of them.</summary>
    /// <param name="field">Column of the answer.</param>
    /// <param name="tables">Names within the question.</param>
    /// <returns>Whether the column cannot stay without the tables.</returns>
    private static bool UsesAny(QuestionField field, HashSet<string> tables)
    {
        foreach (var column in field.Uses())
        {
            if (tables.Contains(column.Table))
            {
                return true;
            }
        }

        foreach (var table in tables)
        {
            if (field.Formula?.Contains($"{table}.", StringComparison.OrdinalIgnoreCase) is true)
            {
                return true;
            }
        }

        return false;
    }
}
