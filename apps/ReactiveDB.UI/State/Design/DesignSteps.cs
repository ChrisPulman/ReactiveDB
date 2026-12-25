// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Writes the statements that turn a stored table into the requested one.</summary>
internal static class DesignSteps
{
    /// <summary>End of the names of generated sequences.</summary>
    private const string SequenceSuffix = "_seq";

    /// <summary>Writes the statements.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="stored">Definition in the source, or null for a new table.</param>
    /// <param name="requested">Requested definition.</param>
    /// <param name="sequences">Names of sequences that exist.</param>
    /// <returns>Ordered steps, empty when nothing differs.</returns>
    /// <exception cref="ArgumentException">The definition is not complete, or the source cannot make the change.</exception>
    internal static IReadOnlyList<DesignStep> Write(ISqlDialect dialect, TableModel? stored, TableModel requested, IReadOnlyList<string> sequences)
    {
        var steps = new List<DesignStep>();
        requested = DesignEdits.WithoutBlanks(requested);
        TypedSql.Check(stored, requested);
        var table = Number(dialect, requested, sequences, steps);
        if (stored is null)
        {
            // The columns of a copied table know their source, which a new table does not have.
            table = table with { Columns = SqlList.Map(table.Columns, static column => column with { Original = null }) };
        }

        var kept = new List<TriggerModel>();
        foreach (var trigger in stored?.Triggers ?? [])
        {
            if (SqlList.Contains(table.Triggers, trigger))
            {
                kept.Add(trigger);
            }
            else
            {
                steps.Add(dialect.Drop(Trigger(stored!, trigger).Item));
            }
        }

        steps.AddRange(stored is null ? dialect.Create(table) : dialect.Alter(stored with { Triggers = kept }, table));
        steps.AddRange(dialect.Describe(stored, table));
        foreach (var trigger in table.Triggers)
        {
            if (!kept.Contains(trigger))
            {
                steps.AddRange(dialect.Create(Trigger(table, trigger)));
            }
        }

        return steps;
    }

    /// <summary>Creates the catalog entry of a trigger with its statement.</summary>
    /// <param name="table">Table.</param>
    /// <param name="trigger">Trigger.</param>
    /// <returns>The entry.</returns>
    internal static SchemaObject Trigger(TableModel table, TriggerModel trigger) =>
        new(new(CatalogKind.Trigger, trigger.Name, table.Item.Schema, trigger.Detail, table.Item.Database) { Owner = table.Item.Name }) { Definition = trigger.Definition };

    /// <summary>Gives numbered columns a sequence when the source has no columns that number themselves.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Requested definition.</param>
    /// <param name="sequences">Names of sequences that exist.</param>
    /// <param name="steps">Receives the steps that create the sequences.</param>
    /// <returns>The definition with defaults that take the next number.</returns>
    private static TableModel Number(ISqlDialect dialect, TableModel table, IReadOnlyList<string> sequences, List<DesignStep> steps)
    {
        if ((dialect.Features & (DialectFeatures.Identity | DialectFeatures.Sequences)) != DialectFeatures.Sequences || DesignEdits.IndexOf(table.Columns, static column => column.IsIdentity) < 0)
        {
            return table;
        }

        var used = new List<string>(sequences);
        return table with
        {
            Columns = SqlList.Map(table.Columns, column =>
            {
                if (!column.IsIdentity)
                {
                    return column;
                }

                var name = DesignNames.Unique($"{table.Item.Name}_{column.Name}", used, SequenceSuffix);
                used.Add(name);
                steps.AddRange(dialect.Create(new SchemaObject(new(CatalogKind.Sequence, name)) { Sequence = new() }));
                return column with { IsIdentity = false, Default = $"{DesignEdits.NextValue}'{name}')" };
            }),
        };
    }
}
