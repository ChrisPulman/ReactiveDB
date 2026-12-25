// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Statements that delete an entry, with everything a person should know before they run.</summary>
/// <param name="Steps">Steps that delete only the entry.</param>
/// <param name="Text">What the entry contains, or an empty text.</param>
/// <param name="Warning">What uses the entry, or an empty text.</param>
/// <param name="LosesData">Whether stored values are deleted for good.</param>
internal sealed record DropPlan(IReadOnlyList<DesignStep> Steps, string Text, string Warning, bool LosesData)
{
    /// <summary>Gets the steps that first delete what uses the entry, or null when nothing can be deleted with it.</summary>
    internal IReadOnlyList<DesignStep>? Everything { get; init; }

    /// <summary>Reads what an entry contains and what uses it.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The plan.</returns>
    internal static async Task<DropPlan> CreateAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        var dependents = await Dependents.FindAsync(session, item, cancellationToken).ConfigureAwait(false);
        var plan = item switch
        {
            { Kind: CatalogKind.Table } => await TableAsync(session, item, cancellationToken).ConfigureAwait(false),
            { Kind: CatalogKind.Schema } => await SchemaAsync(session, item, cancellationToken).ConfigureAwait(false),
            { Kind: not CatalogKind.Trigger, Owner: not null } => await PartAsync(session, item, cancellationToken).ConfigureAwait(false),
            _ => new([session.Dialect.Drop(item)], string.Empty, string.Empty, false),
        };
        if (dependents is null)
        {
            return plan with { Warning = "This source cannot list what uses this entry." };
        }

        var others = DesignEdits.Without(dependents, dependent => IsPart(item, dependent));
        if (others.Count == 0)
        {
            return plan;
        }

        var before = await ReleaseAsync(session, item, others, cancellationToken).ConfigureAwait(false);
        return plan with
        {
            Warning = $"Used by {Dependents.List(others)}. Whatever still uses {item.Name} keeps it from being deleted, or stops working afterwards."
                + (before.Count == 0 ? string.Empty : " The option below deletes these parts first."),
            Everything = before.Count == 0 ? null : [.. before, .. plan.Steps],
        };
    }

    /// <summary>Reports whether a dependent goes away together with the entry.</summary>
    /// <param name="item">Entry.</param>
    /// <param name="dependent">Entry that uses it.</param>
    /// <returns>Whether it is a part of the same table.</returns>
    private static bool IsPart(CatalogItem item, DependentModel dependent)
    {
        var table = item.Kind is CatalogKind.Column ? item.Owner : item.Name;
        return dependent.Item.Schema == item.Schema && (dependent.Item.Owner ?? dependent.Item.Name) == table && (item.Kind is not CatalogKind.Column || dependent.Kind is not DependencyKind.Trigger);
    }

    /// <summary>Plans the end of a table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Table.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The plan without dependents.</returns>
    private static async Task<DropPlan> TableAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        var table = await RowTotal.ReadAsync(session, await session.DescribeAsync(item, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        var steps = new List<DesignStep> { session.Dialect.Drop(table.Item) };
        foreach (var sequence in await SequencesAsync(session, table, cancellationToken).ConfigureAwait(false))
        {
            steps.Add(session.Dialect.Drop(sequence) with { Summary = $"Delete sequence {sequence.Name}, which numbers only this table" });
        }

        return new(steps, $"{item.Name} has {Counts.Rows(table)}. {(table.Rows == 0 ? "Only the table is deleted." : "All of its data is deleted for good.")}", string.Empty, table.Rows != 0);
    }

    /// <summary>Finds the sequences that only number the rows of one ReactiveDB table. Servers delete theirs with the table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The sequences.</returns>
    private static async Task<List<CatalogItem>> SequencesAsync(IDataSession session, TableModel table, CancellationToken cancellationToken)
    {
        var found = new List<CatalogItem>();
        if (session.Dialect != SqlDialects.Native || table.Item.Database is not null)
        {
            return found;
        }

        foreach (var column in table.Columns)
        {
            if (!DesignEdits.IsNumbered(column) || column.Default?.Split('\'') is not [_, { } name, ..])
            {
                continue;
            }

            var sequence = new CatalogItem(CatalogKind.Sequence, name);
            var users = await Dependents.FindAsync(session, sequence, cancellationToken).ConfigureAwait(false) ?? [];
            if (DesignEdits.IndexOf(users, user => user.Item.Owner != table.Item.Name || user.Item.Schema != table.Item.Schema) < 0)
            {
                found.Add(sequence);
            }
        }

        return found;
    }

    /// <summary>Plans the end of a schema.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Schema.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The plan without dependents.</returns>
    private static async Task<DropPlan> SchemaAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        var (tables, views) = (0, 0);
        long? rows = 0;
        await foreach (var entry in session.Catalog!.BrowseAsync(item, cancellationToken).ConfigureAwait(false))
        {
            views += entry.Kind is CatalogKind.View ? 1 : 0;
            if (entry.Kind is not CatalogKind.Table)
            {
                continue;
            }

            // Servers do not know the rows of a table until they counted it once.
            tables++;
            rows += entry.Rows is >= 0 ? entry.Rows : null;
        }

        var content = rows is { } count ? $"about {Counts.Of(count, "row")}" : "an unknown number of rows";
        var text = tables + views == 0
            ? $"{item.Name} has no tables or views."
            : $"{item.Name} has {Counts.Of(tables, "table")} with {content} and {Counts.Of(views, "view")}. All of them are deleted for good.";
        var steps = session.Dialect == SqlDialects.SqlServer
            ? await SchemaRemoval.WriteAsync(session, item, cancellationToken).ConfigureAwait(false)
            : [session.Dialect.Drop(item)];
        return new(steps, text, string.Empty, tables != 0);
    }

    /// <summary>Plans the end of a part of a table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Column, key, reference, check or index.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The plan without dependents.</returns>
    /// <exception cref="ArgumentException">The part no longer exists.</exception>
    private static async Task<DropPlan> PartAsync(IDataSession session, CatalogItem item, CancellationToken cancellationToken)
    {
        var owner = new CatalogItem(CatalogKind.Table, item.Owner!, item.Schema, null, item.Database);
        var table = await session.DescribeAsync(owner, cancellationToken).ConfigureAwait(false);
        var steps = DesignSteps.Write(session.Dialect, table, PartEdits.Remove(table, PartEdits.Locate(table, item), session.Dialect), []);
        if (item.Kind is CatalogKind.Column)
        {
            table = await RowTotal.ReadAsync(session, table, cancellationToken).ConfigureAwait(false);
        }

        var losesData = item.Kind is CatalogKind.Column && table.Rows != 0;
        return new(steps, losesData ? $"{item.Owner} has {Counts.Rows(table)}. All values in {item.Name} are deleted for good." : string.Empty, string.Empty, losesData);
    }

    /// <summary>Writes the steps that delete what uses an entry. Functions stay, because they can do other work too.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Entry.</param>
    /// <param name="dependents">Entries that use it.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Ordered steps.</returns>
    private static async Task<List<DesignStep>> ReleaseAsync(IDataSession session, CatalogItem item, IReadOnlyList<DependentModel> dependents, CancellationToken cancellationToken)
    {
        var steps = new List<DesignStep>();
        foreach (var view in await Dependents.ViewsAsync(session, dependents, cancellationToken).ConfigureAwait(false))
        {
            steps.Add(session.Dialect.Drop(view));
        }

        var tables = new HashSet<(string? Schema, string Name)>();
        foreach (var dependent in dependents)
        {
            var name = dependent.Kind switch
            {
                DependencyKind.ForeignKey => dependent.Item.Kind is CatalogKind.Table ? dependent.Item.Name : dependent.Item.Owner,
                DependencyKind.Default => dependent.Item.Owner,
                _ => null,
            };
            if (dependent.Kind is DependencyKind.Trigger)
            {
                steps.Add(session.Dialect.Drop(dependent.Item));
            }

            if (name is null || !tables.Add((dependent.Item.Schema, name)))
            {
                continue;
            }

            var other = await session.DescribeAsync(new(CatalogKind.Table, name, dependent.Item.Schema, null, item.Database), cancellationToken).ConfigureAwait(false);
            steps.AddRange(DesignSteps.Write(session.Dialect, other, Release(other, item), []));
        }

        return steps;
    }

    /// <summary>Removes the references and default values that use an entry.</summary>
    /// <param name="table">Table that uses the entry.</param>
    /// <param name="item">Entry.</param>
    /// <returns>The changed table.</returns>
    private static TableModel Release(TableModel table, CatalogItem item)
    {
        var (target, column) = item.Kind is CatalogKind.Column ? (item.Owner, item.Name) : (item.Name, null);

        // SQLite does not name the schema of its main database.
        return table with
        {
            ForeignKeys = DesignEdits.Without(table.ForeignKeys, key =>
                key.Target.Name == target
                && (item.Schema is null || (key.Target.Schema ?? table.Item.Schema ?? item.Schema) == item.Schema)
                && (column is null || SqlList.Contains(key.TargetColumns, column))),
            Columns = item.Kind is CatalogKind.Sequence
                ? SqlList.Map(table.Columns, entry => entry.Default?.Contains($"'{item.Name}'", StringComparison.Ordinal) == true ? entry with { Default = null } : entry)
                : table.Columns,
        };
    }
}
