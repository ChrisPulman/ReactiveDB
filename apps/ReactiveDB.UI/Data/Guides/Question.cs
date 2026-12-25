// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>A question about one or several tables, described without SQL. It can be saved and asked again.</summary>
/// <param name="Tables">Tables. The first one is the subject of the question.</param>
internal sealed record Question(IReadOnlyList<QuestionTable> Tables)
{
    /// <summary>Gets the columns of the answer. Without any, the answer has the columns of the first table.</summary>
    public IReadOnlyList<QuestionField> Fields { get; init; } = [];

    /// <summary>Gets the conditions that must all hold.</summary>
    public IReadOnlyList<QuestionFilter> Filters { get; init; } = [];

    /// <summary>Gets the sort keys. Without any, groups are sorted by their names.</summary>
    public IReadOnlyList<QuestionSort> Sorts { get; init; } = [];

    /// <summary>Gets the largest number of rows, or zero for all.</summary>
    public int Limit { get; init; }

    /// <summary>Gets a value indicating whether equal rows are shown once.</summary>
    public bool IsDistinct { get; init; }

    /// <summary>Gets a value indicating whether rows are combined into groups.</summary>
    internal bool HasTotals
    {
        get
        {
            foreach (var column in Fields)
            {
                if (column.Total is not TotalKind.None)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Finds a column of the answer.</summary>
    /// <param name="label">Name in the answer.</param>
    /// <returns>Its position, or -1.</returns>
    internal int IndexOf(string label)
    {
        for (var index = 0; index < Fields.Count; index++)
        {
            if (string.Equals(Fields[index].Label, label, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Finds a table by its name within the question.</summary>
    /// <param name="alias">Name within the question.</param>
    /// <returns>The table, or null.</returns>
    internal QuestionTable? Table(string alias)
    {
        foreach (var table in Tables)
        {
            if (table.Alias == alias)
            {
                return table;
            }
        }

        return null;
    }
}
