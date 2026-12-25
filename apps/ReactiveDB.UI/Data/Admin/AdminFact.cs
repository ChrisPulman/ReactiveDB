// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Admin;

/// <summary>One fact shown at the top of a source.</summary>
/// <param name="Name">What the value means.</param>
/// <param name="Value">Value as text.</param>
/// <param name="Help">Longer explanation, or an empty string.</param>
internal sealed record AdminFact(string Name, string Value, string Help = "")
{
    /// <summary>Gets the used part of a limit from zero to one, or null when there is no limit.</summary>
    internal double? Share { get; init; }

    /// <summary>Creates a fact for each value of the first row of a list.</summary>
    /// <param name="table">List.</param>
    /// <returns>Facts for the values that are present.</returns>
    internal static List<AdminFact> From(AdminTable table)
    {
        var facts = new List<AdminFact>(table.Columns.Count);
        if (table.Rows is not [var row, ..])
        {
            return facts;
        }

        for (var index = 0; index < Math.Min(row.Length, table.Columns.Count); index++)
        {
            var column = table.Columns[index];
            if (AdminText.Format(row[index], column.Format) is { Length: > 0 } text)
            {
                facts.Add(new(column.Title, text));
            }
        }

        return facts;
    }
}
