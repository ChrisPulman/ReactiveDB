// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Finds changed descriptions of a table and its columns.</summary>
internal static class TableComments
{
    /// <summary>Writes one step for each changed description.</summary>
    /// <param name="before">Stored definition, or null for a new table.</param>
    /// <param name="after">Requested definition.</param>
    /// <param name="write">Writes the statement for a column, or for the table when it is null, from the stored and the requested text.</param>
    /// <returns>The steps.</returns>
    internal static IReadOnlyList<DesignStep> Write(TableModel? before, TableModel after, Func<ColumnModel?, string?, string?, string> write)
    {
        var steps = new List<DesignStep>();
        Add(null, after.Item.Name, before?.Comment, after.Comment);
        foreach (var column in after.Columns)
        {
            Add(column, column.Name, before is null || column.Original is null ? null : before.Column(column.Original)?.Comment, column.Comment);
        }

        return steps;

        void Add(ColumnModel? column, string name, string? stored, string? requested)
        {
            var (current, wanted) = (Clean(stored), Clean(requested));
            if (current != wanted)
            {
                steps.Add(new(write(column, current, wanted), wanted is null ? $"Remove the description of {name}" : $"Describe {name}"));
            }
        }
    }

    /// <summary>Treats an empty description as none.</summary>
    /// <param name="text">Description, or null.</param>
    /// <returns>The text, or null.</returns>
    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
