// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>Maintains referential constraints across statement and catalog boundaries.</summary>
internal static class SqlRelations
{
    /// <summary>Rebuilds dependencies only after all tables and journal deltas have loaded.</summary>
    /// <param name="snapshot">Final recovered catalog.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <returns>Snapshot with validated reverse indexes.</returns>
    internal static DatabaseSnapshot Restore(DatabaseSnapshot snapshot, CancellationToken token)
    {
        var relations = snapshot.Relations;
        foreach (var pair in snapshot.Tables)
        {
            if (pair.Value is SqlTable child)
            {
                foreach (var reference in child.Layout.References)
                {
                    var (bound, parent) = Bind(snapshot, pair.Key, child, reference);
                    relations = relations.Add(bound.Restore(child, parent, token));
                }
            }
        }

        return WithRelations(snapshot, relations);
    }

    /// <summary>Validates recovered relations while yielding across catalog and row batches.</summary>
    /// <param name="snapshot">Final recovered catalog.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <param name="onBatch">Optional observer at the recovery batch boundary.</param>
    /// <returns>Snapshot with validated reverse indexes.</returns>
    internal static async ValueTask<DatabaseSnapshot> RestoreAsync(DatabaseSnapshot snapshot, CancellationToken token, Action? onBatch = null)
    {
        var work = new RelationRecoveryWork(onBatch, token);
        var relations = snapshot.Relations.ToBuilder();
        foreach (var pair in snapshot.Tables)
        {
            await work.CheckpointAsync().ConfigureAwait(false);
            if (pair.Value is SqlTable child)
            {
                foreach (var reference in child.Layout.References)
                {
                    await work.CheckpointAsync().ConfigureAwait(false);
                    var (bound, parent) = Bind(snapshot, pair.Key, child, reference);
                    relations.Add(await bound.RestoreAsync(child, parent, work).ConfigureAwait(false));
                }
            }
        }

        token.ThrowIfCancellationRequested();
        return WithRelations(snapshot, relations.ToImmutable());
    }

    /// <summary>Removes outgoing dependencies and restricts incoming ones.</summary>
    /// <param name="relations">Previous catalog bindings.</param>
    /// <param name="name">Table being dropped or replaced.</param>
    /// <returns>Remaining relationships.</returns>
    /// <exception cref="InvalidOperationException">Another table depends on the target.</exception>
    internal static ImmutableArray<SqlRelation> Remove(ImmutableArray<SqlRelation> relations, string name)
    {
        for (var index = relations.Length - 1; index >= 0; index--)
        {
            var relation = relations[index];
            if (relation.Child.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                relations = relations.RemoveAt(index);
            }
            else if (relation.Parent.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Table '{SqlSchemaNames.Display(relation.Child)}' still references '{SqlSchemaNames.Display(name)}'.");
            }
        }

        return relations;
    }

    /// <summary>Resolves references before making a new declaration visible.</summary>
    /// <param name="transaction">Current catalog.</param>
    /// <param name="name">New table name.</param>
    /// <param name="child">Proposed table.</param>
    /// <returns>Updated dependency set.</returns>
    internal static ImmutableArray<SqlRelation> Create(DatabaseTransaction transaction, string name, SqlTable child)
    {
        var relations = Remove(transaction.Relations, name);
        foreach (var reference in child.Layout.References)
        {
            var parent = reference.Parent.Equals(name, StringComparison.OrdinalIgnoreCase) ? child : transaction.Parent(reference.Parent);
            relations = relations.Add(SqlRelation.Bind(name, child.Layout, reference, parent.Layout));
        }

        return relations;
    }

    /// <summary>Validates both sides against the final statement state.</summary>
    /// <param name="transaction">Transaction catalog.</param>
    /// <param name="name">Changed table.</param>
    /// <param name="before">Previous version.</param>
    /// <param name="after">Proposed version.</param>
    /// <param name="keys">Changed identities.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Updated immutable reference counts.</returns>
    internal static ImmutableArray<SqlRelation> Apply(DatabaseTransaction transaction, string name, SqlTable before, SqlTable after, HashSet<object> keys, CancellationToken token)
    {
        var relations = transaction.Relations;
        for (var index = 0; index < relations.Length; index++)
        {
            var relation = relations[index];
            var parent = relation.Parent.Equals(name, StringComparison.OrdinalIgnoreCase);
            if (relation.Child.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                relation = relation.Apply(before, after, parent ? after : transaction.Parent(relation.Parent), keys, token);
                relations = relations.SetItem(index, relation);
            }

            if (parent)
            {
                relation.CheckParent(before, after, keys, token);
            }
        }

        return relations;
    }

    /// <summary>Binds a recovered declaration to its parent table.</summary>
    /// <param name="snapshot">Recovered catalog.</param>
    /// <param name="name">Declaring table name.</param>
    /// <param name="child">Declaring table.</param>
    /// <param name="reference">Declared reference.</param>
    /// <returns>Bound relation and its parent table.</returns>
    private static (SqlRelation Bound, SqlTable Parent) Bind(DatabaseSnapshot snapshot, string name, SqlTable child, SqlReference reference)
    {
        var parent = (SqlTable)snapshot.Tables[reference.Parent];
        return (SqlRelation.Bind(name, child.Layout, reference, parent.Layout), parent);
    }

    /// <summary>Attaches validated relations without changing snapshot identity.</summary>
    /// <param name="snapshot">Recovered snapshot.</param>
    /// <param name="relations">Validated reverse indexes.</param>
    /// <returns>Snapshot with its validated relations.</returns>
    private static DatabaseSnapshot WithRelations(DatabaseSnapshot snapshot, ImmutableArray<SqlRelation> relations) =>
        relations.IsEmpty ? snapshot : new(snapshot.Version, snapshot.Tables, snapshot.CommitId, snapshot.RandomState)
        {
            Relations = relations,
            Sequences = snapshot.Sequences,
            Definitions = snapshot.Definitions,
        };
}
