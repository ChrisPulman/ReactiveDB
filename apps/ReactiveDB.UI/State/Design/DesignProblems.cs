// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Finds mistakes in column names while a person types.</summary>
internal static class DesignProblems
{
    /// <summary>Checks the names of every column.</summary>
    /// <param name="table">Table.</param>
    /// <param name="dialect">Rules of the source.</param>
    /// <returns>A message for each column with a mistake, by position.</returns>
    internal static Dictionary<int, string> Find(TableModel table, ISqlDialect dialect)
    {
        var problems = new Dictionary<int, string>();
        var names = new Dictionary<string, int>(table.Columns.Count, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < table.Columns.Count; index++)
        {
            var column = table.Columns[index];
            var name = column.Name;
            if (string.IsNullOrWhiteSpace(name))
            {
                if (column.Original is not null)
                {
                    problems[index] = $"Enter a name for {column.Original}.";
                }

                continue;
            }

            if (!names.TryAdd(name, index))
            {
                problems[index] = $"Two columns are named {name}.";
            }
            else if (name != column.Original && Refusal(dialect, name) is { } refusal)
            {
                problems[index] = refusal;
            }
        }

        return problems;
    }

    /// <summary>Asks the source whether a column can have a name.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="name">Name.</param>
    /// <returns>Why it cannot, or null.</returns>
    private static string? Refusal(ISqlDialect dialect, string name)
    {
        try
        {
            _ = dialect.Declared(name);
            return null;
        }
        catch (ArgumentException error)
        {
            return ErrorText.For(error);
        }
    }
}
