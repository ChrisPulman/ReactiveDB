// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Indexes the number of child rows that require each parent key.</summary>
/// <param name="Child">Declaring table.</param>
/// <param name="Parent">Referenced table.</param>
/// <param name="Projection">Child columns in parent index order.</param>
/// <param name="Index">Referenced unique index, or minus one for the primary key.</param>
internal sealed record SqlRelation(string Child, string Parent, SqlUniqueIndex Projection, int Index)
{
    /// <summary>Gets populated key counts for this version.</summary>
    private ImmutableDictionary<object, int> Counts { get; init; } = ImmutableDictionary<object, int>.Empty;

    /// <summary>Binds child components in parent index order.</summary>
    /// <param name="name">Declaring table name.</param>
    /// <param name="layout">Child layout.</param>
    /// <param name="reference">Declared reference.</param>
    /// <param name="parent">Referenced layout.</param>
    /// <returns>Bound relationship.</returns>
    /// <exception cref="FormatException">Invalid foreign key.</exception>
    internal static SqlRelation Bind(string name, SqlLayout layout, SqlReference reference, SqlLayout parent)
    {
        var target = reference.Target;
        var index = -1;
        var positions = parent.Positions;
        if (target.Length != 0 && !(parent.KeyColumns.Count == target.Length && parent.KeyColumns.SetEquals(target)))
        {
            index = Array.FindIndex(parent.EmptyIndexes, candidate => candidate.Matches(target));
            if (index < 0)
            {
                throw new FormatException("REFERENCES requires a complete PRIMARY KEY or UNIQUE constraint.");
            }

            positions = parent.EmptyIndexes[index].Positions;
        }

        if (reference.Local.Length != positions.Length)
        {
            throw new FormatException("Foreign key column counts must match.");
        }

        var names = new string[positions.Length];
        for (var part = 0; part < positions.Length; part++)
        {
            var column = parent.Columns[positions[part]];
            var source = target.Length == 0 ? part : Array.FindIndex(target, value => value.Equals(column.Name, StringComparison.OrdinalIgnoreCase));
            names[part] = reference.Local[source];
            var offset = layout.Selectors.IndexOf(names[part]);
            if (offset < 0 || !layout.Columns[offset].Compatible(column))
            {
                throw new FormatException("Foreign keys require existing columns with matching types.");
            }
        }

        return new(name, reference.Parent, new(names, layout), index);
    }

    /// <summary>Builds the reverse index once after journal recovery.</summary>
    /// <param name="child">Recovered child table.</param>
    /// <param name="parent">Recovered parent table.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Validated relationship.</returns>
    internal SqlRelation Restore(SqlTable child, SqlTable parent, CancellationToken token)
    {
        var counts = Counts.ToBuilder();
        foreach (var pair in child.Data.Current.Rows)
        {
            token.ThrowIfCancellationRequested();
            Add(counts, pair.Value, parent);
        }

        return this with { Counts = counts.ToImmutable() };
    }

    /// <summary>Builds the reverse index using the shared recovery work budget.</summary>
    /// <param name="child">Recovered child table.</param>
    /// <param name="parent">Recovered parent table.</param>
    /// <param name="work">Catalog and row batch checkpoints.</param>
    /// <returns>Validated relationship.</returns>
    internal async ValueTask<SqlRelation> RestoreAsync(SqlTable child, SqlTable parent, RelationRecoveryWork work)
    {
        var counts = Counts.ToBuilder();
        foreach (var pair in child.Data.Current.Rows)
        {
            if (work.Advance())
            {
                // Freeze the current batch so finalization does not walk every recovered key.
                _ = counts.ToImmutable();
                await work.YieldAsync().ConfigureAwait(false);
            }

            Add(counts, pair.Value, parent);
        }

        return this with { Counts = counts.ToImmutable() };
    }

    /// <summary>Revalidates changed child rows and updates reference counts.</summary>
    /// <param name="before">Old child rows.</param>
    /// <param name="after">New child rows.</param>
    /// <param name="parent">Parent index visible to this statement.</param>
    /// <param name="keys">Changed identities.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Updated relationship.</returns>
    internal SqlRelation Apply(SqlTable before, SqlTable after, SqlTable parent, HashSet<object> keys, CancellationToken token)
    {
        var counts = Counts.ToBuilder();
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            if (before.Data.Current.Rows.TryGetValue(key, out var previous) && Projection.Key(previous) is { } old)
            {
                var count = counts[old];
                if (count == 1)
                {
                    _ = counts.Remove(old);
                }
                else
                {
                    counts[old] = count - 1;
                }
            }

            if (after.Data.Current.Rows.TryGetValue(key, out var row))
            {
                Add(counts, row, parent);
            }
        }

        return this with { Counts = counts.ToImmutable() };
    }

    /// <summary>Rejects removal of the last owner of a referenced value.</summary>
    /// <param name="before">Original parent version.</param>
    /// <param name="after">New parent version.</param>
    /// <param name="keys">Affected identities.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <exception cref="InvalidOperationException">A child still references a removed value.</exception>
    internal void CheckParent(SqlTable before, SqlTable after, HashSet<object> keys, CancellationToken token)
    {
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            if (!before.Data.Current.Rows.TryGetValue(key, out var row))
            {
                continue;
            }

            var value = Index < 0 ? key : before.Indexes[Index].Key(row);
            if (value is not null && Counts.ContainsKey(value) && !Contains(after, value))
            {
                throw SqlDiagnostic.Constraint($"A row in '{SqlSchemaNames.Display(Child)}' still references '{SqlSchemaNames.Display(Parent)}'.");
            }
        }
    }

    /// <summary>Checks existence using the referenced index.</summary>
    /// <param name="table">Parent version.</param>
    /// <param name="key">Non-null tuple.</param>
    /// <returns>Whether the tuple exists.</returns>
    private bool Contains(SqlTable table, object key) =>
        Index < 0 ? table.Data.Current.Rows.ContainsKey(key) : table.Indexes[Index].Entries.ContainsKey(key);

    /// <summary>Checks and counts a non-null child tuple.</summary>
    /// <param name="counts">Candidate reverse index.</param>
    /// <param name="row">Child record.</param>
    /// <param name="parent">Parent version.</param>
    /// <exception cref="InvalidOperationException">A referenced parent is missing.</exception>
    private void Add(ImmutableDictionary<object, int>.Builder counts, SqlRecord row, SqlTable parent)
    {
        if (Projection.Key(row) is not { } value)
        {
            return;
        }

        if (!Contains(parent, value))
        {
            throw SqlDiagnostic.Constraint($"Foreign key in '{SqlSchemaNames.Display(Child)}' has no matching row in '{SqlSchemaNames.Display(Parent)}'.");
        }

        _ = counts.TryGetValue(value, out var count);
        counts[value] = count + 1;
    }
}
