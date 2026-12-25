// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Changes checked against the table and sorted by kind. Deletes run first, because they free keys that other changes use.</summary>
internal sealed class ChangePlan
{
    /// <summary>Initializes a new instance of the <see cref="ChangePlan"/> class.</summary>
    /// <param name="table">Prepared table.</param>
    /// <param name="key">Positions of the key columns.</param>
    private ChangePlan(TableModel table, int[] key)
    {
        Table = table;
        Key = key;
    }

    /// <summary>Gets the table.</summary>
    internal TableModel Table { get; }

    /// <summary>Gets the positions of the key columns.</summary>
    internal int[] Key { get; }

    /// <summary>Gets the removed rows.</summary>
    internal List<PlannedChange> Deletes { get; } = [];

    /// <summary>Gets the changed rows, including those whose values are the same as before.</summary>
    internal List<PlannedChange> Updates { get; } = [];

    /// <summary>Gets the new rows in order.</summary>
    internal List<PlannedChange> Inserts { get; } = [];

    /// <summary>Gets the number of changes.</summary>
    internal int Count => Deletes.Count + Updates.Count + Inserts.Count;

    /// <summary>Checks changes and sorts them.</summary>
    /// <param name="table">Prepared table.</param>
    /// <param name="changes">Ordered changes.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="InvalidOperationException">The table cannot be edited.</exception>
    /// <exception cref="RowChangeException">A change does not fit the table.</exception>
    internal static ChangePlan Create(TableModel table, IReadOnlyList<RowChange> changes)
    {
        if (table.ReadOnlyReason is { } reason)
        {
            throw new InvalidOperationException(reason);
        }

        var ordinals = Ordinals(table);
        var plan = new ChangePlan(table, KeyOrdinals(table, ordinals));
        var seen = new HashSet<RowKey>(changes.Count);
        for (var index = 0; index < changes.Count; index++)
        {
            var change = changes[index];
            var original = change.Kind is RowChangeKind.Insert ? [] : change.Original ?? throw Reject(index, null, "The original values of this row are missing. Refresh the table and try again.");
            var key = change.Kind is RowChangeKind.Insert ? new([]) : RowKey.Of(original, plan.Key);
            if (change.Kind is not RowChangeKind.Insert && !seen.Add(key))
            {
                throw Reject(index, null, "This row is changed twice. Save the first change, and then change the row again.");
            }

            plan.Add(new(index, change.Kind, key, original, change.Kind is RowChangeKind.Delete ? [] : Values(table, ordinals, index, change)));
        }

        return plan;
    }

    /// <summary>Finds columns by name.</summary>
    /// <param name="table">Table.</param>
    /// <returns>Positions by exact name.</returns>
    internal static Dictionary<string, int> Ordinals(TableModel table)
    {
        var ordinals = new Dictionary<string, int>(table.Columns.Count, StringComparer.Ordinal);
        for (var index = 0; index < table.Columns.Count; index++)
        {
            ordinals[table.Columns[index].Name] = index;
        }

        return ordinals;
    }

    /// <summary>Finds the key columns.</summary>
    /// <param name="table">Table with a row key.</param>
    /// <param name="ordinals">Positions by name.</param>
    /// <returns>Positions in key order.</returns>
    /// <exception cref="InvalidOperationException">The table has no key.</exception>
    internal static int[] KeyOrdinals(TableModel table, Dictionary<string, int> ordinals)
    {
        var names = table.RowKey;
        if (names.Count == 0)
        {
            throw new InvalidOperationException("This table has no primary key, so its rows cannot be told apart.");
        }

        var key = new int[names.Count];
        for (var index = 0; index < key.Length; index++)
        {
            key[index] = ordinals[names[index]];
        }

        return key;
    }

    /// <summary>Lists the changes of stored rows.</summary>
    /// <returns>Deletes, then updates.</returns>
    internal List<PlannedChange> Existing() => [.. Deletes, .. Updates];

    /// <summary>Resolves column names and leaves out values that stay the same.</summary>
    /// <param name="table">Table.</param>
    /// <param name="ordinals">Positions by name.</param>
    /// <param name="index">Position of the change.</param>
    /// <param name="change">Update or insert.</param>
    /// <returns>Positions and values.</returns>
    /// <exception cref="RowChangeException">A column is unknown or computed.</exception>
    private static (int Column, object? Value)[] Values(TableModel table, Dictionary<string, int> ordinals, int index, RowChange change)
    {
        var values = new List<(int Column, object? Value)>(change.Values.Count);
        foreach (var (name, value) in change.Values)
        {
            if (!ordinals.TryGetValue(name, out var column))
            {
                throw Reject(index, name, $"The table has no column '{name}'.");
            }

            if (table.Columns[column].Computed is not null)
            {
                throw Reject(index, name, $"The source computes '{name}', so it cannot be changed.");
            }

            if (change.Original is null || !ValueComparer.Same(ValueComparer.At(change.Original, column), value))
            {
                values.Add((column, value));
            }
        }

        values.Sort(static (left, right) => left.Column.CompareTo(right.Column));
        return [.. values];
    }

    /// <summary>Creates the exception for a rejected change.</summary>
    /// <param name="index">Position of the change.</param>
    /// <param name="column">Column, or null.</param>
    /// <param name="message">Reason.</param>
    /// <returns>The exception.</returns>
    private static RowChangeException Reject(int index, string? column, string message) => new(message) { Index = index, Column = column };

    /// <summary>Adds a change to its list.</summary>
    /// <param name="change">Resolved change.</param>
    private void Add(PlannedChange change)
    {
        var list = change.Kind switch
        {
            RowChangeKind.Delete => Deletes,
            RowChangeKind.Insert => Inserts,
            _ => Updates,
        };
        list.Add(change);
    }
}
