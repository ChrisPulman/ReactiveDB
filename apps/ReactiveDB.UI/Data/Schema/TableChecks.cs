// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Finds mistakes in a requested definition that no source accepts.</summary>
internal static class TableChecks
{
    /// <summary>Rejects an incomplete or contradictory definition.</summary>
    /// <param name="table">Requested definition.</param>
    /// <param name="names">Column name comparison.</param>
    /// <exception cref="ArgumentException">The definition has a mistake. The message can be shown as it is.</exception>
    internal static void Validate(TableModel table, StringComparer names)
    {
        var columns = ValidateNames(table, names);
        ValidateKeys(table.Keys, columns);
        foreach (var reference in table.ForeignKeys)
        {
            ValidateReference(reference, columns);
        }

        foreach (var check in table.Checks)
        {
            _ = Require.Text(check.Expression, "Enter a condition for every check.");
        }

        foreach (var index in table.Indexes)
        {
            _ = Require.Text(index.Name, "Enter a name for every index.");
            Require.That(index.Parts.Count != 0, $"Choose at least one column for index {index.Name}.");
            foreach (var part in index.Parts)
            {
                var expression = IndexPart.Parse(part).Expression;
                Require.That(!SqlName.IsSimple(expression) || columns.Contains(expression), $"Index {index.Name} uses {expression}, which is not a column of the table.");
            }
        }
    }

    /// <summary>Rejects a table without a name or columns, and columns without a name of their own.</summary>
    /// <param name="table">Requested definition.</param>
    /// <param name="names">Column name comparison.</param>
    /// <returns>The column names.</returns>
    /// <exception cref="ArgumentException">The definition has a mistake. The message can be shown as it is.</exception>
    internal static HashSet<string> ValidateNames(TableModel table, StringComparer names)
    {
        _ = Require.Text(table.Item.Name, "Enter a name for the table.");
        Require.That(table.Columns.Count != 0, "Add at least one column.");
        var columns = new HashSet<string>(names);
        foreach (var column in table.Columns)
        {
            _ = Require.Text(column.Name, "Enter a name for every column.");
            Require.That(columns.Add(column.Name), $"Two columns are named {column.Name}.");
        }

        return columns;
    }

    /// <summary>Rejects incomplete keys and a second primary key.</summary>
    /// <param name="keys">Keys.</param>
    /// <param name="columns">Columns of the table.</param>
    private static void ValidateKeys(IReadOnlyList<KeyModel> keys, HashSet<string> columns)
    {
        var hasPrimary = false;
        foreach (var key in keys)
        {
            Require.That(!hasPrimary || !key.IsPrimary, "A table can have only one primary key.");
            hasPrimary |= key.IsPrimary;
            ValidateColumns(columns, key.Columns, key.IsPrimary ? "The primary key" : "The unique key");
        }
    }

    /// <summary>Rejects an incomplete reference.</summary>
    /// <param name="reference">Reference.</param>
    /// <param name="columns">Columns of the table.</param>
    private static void ValidateReference(ForeignKeyModel reference, HashSet<string> columns)
    {
        _ = Require.Text(reference.Target.Name, "Choose the table that the reference points to.");
        var subject = $"The reference to {reference.Target.Name}";
        ValidateColumns(columns, reference.Columns, subject);
        Require.That(
            reference.TargetColumns.Count == 0 || reference.TargetColumns.Count == reference.Columns.Count,
            $"{subject} needs the same number of columns on both sides.");
    }

    /// <summary>Requires distinct, existing columns.</summary>
    /// <param name="columns">Columns of the table.</param>
    /// <param name="used">Columns of the key or reference.</param>
    /// <param name="subject">Start of the message.</param>
    private static void ValidateColumns(HashSet<string> columns, IReadOnlyList<string> used, string subject)
    {
        Require.That(used.Count != 0, $"{subject} needs at least one column.");
        var seen = new HashSet<string>(columns.Comparer);
        foreach (var name in used)
        {
            Require.That(columns.Contains(name), $"{subject} uses {name}, which is not a column of this table.");
            Require.That(seen.Add(name), $"{subject} uses {name} twice.");
        }
    }
}
