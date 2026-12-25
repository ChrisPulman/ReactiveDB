// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Difference between two versions of a table or view.</summary>
/// <param name="Kind">Kind of difference.</param>
/// <param name="Item">Table or view in the structure that is changed.</param>
/// <param name="Wanted">Requested definition, or null when nothing asks for it.</param>
/// <param name="Stored">Stored definition, or null when it does not exist.</param>
internal sealed record StructureDifference(DifferenceKind Kind, CatalogItem Item, TableModel? Wanted, TableModel? Stored)
{
    /// <summary>Gets what differs, one sentence for each difference.</summary>
    internal IReadOnlyList<string> Details { get; private init; } = [];

    /// <summary>Gets what the target cannot have in the same way.</summary>
    internal IReadOnlyList<string> Notes { get; private init; } = [];

    /// <summary>Gets the reason why the difference cannot be removed, or an empty text.</summary>
    internal string Problem { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether it is a view.</summary>
    internal bool IsView => Item.Kind is CatalogKind.View;

    /// <summary>Gets a value indicating whether the difference can be removed.</summary>
    internal bool CanChange => Kind is not DifferenceKind.Same && Problem.Length == 0;

    /// <summary>Compares a table of the source with its counterpart.</summary>
    /// <param name="translation">Writes tables for the target.</param>
    /// <param name="dialect">Rules of the target.</param>
    /// <param name="table">Table or view of the source.</param>
    /// <param name="stored">Counterpart, or null.</param>
    /// <returns>The difference.</returns>
    internal static StructureDifference Create(StructureTranslation translation, ISqlDialect dialect, TableModel table, TableModel? stored)
    {
        if (table.Item.Kind is CatalogKind.View)
        {
            return CreateView(translation.ConvertView(table, stored), stored);
        }

        var (wanted, notes) = translation.Convert(table, stored);
        if (stored is null)
        {
            return new(DifferenceKind.Missing, wanted.Item, wanted, null) { Details = [Contents(wanted)], Notes = notes, Problem = Check(dialect, wanted) };
        }

        try
        {
            var details = Compare(dialect, stored, wanted);
            var kind = details.Count == 0 ? DifferenceKind.Same : DifferenceKind.Changed;
            return new(kind, stored.Item, wanted, stored) { Details = details, Notes = notes };
        }
        catch (ArgumentException error)
        {
            return new(DifferenceKind.Changed, stored.Item, wanted, stored) { Notes = notes, Problem = ErrorText.For(error) };
        }
    }

    /// <summary>Describes a table that only the target has.</summary>
    /// <param name="stored">Table or view.</param>
    /// <returns>The difference.</returns>
    internal static StructureDifference CreateExtra(TableModel stored) => new(DifferenceKind.Extra, stored.Item, null, stored)
    {
        Details = [stored.Item.Kind is CatalogKind.View ? "Its query would be deleted. No rows are lost." : $"{Contents(stored)}. Its rows would be deleted."],
    };

    /// <summary>Compares the table again as it is after the tables that it refers to have changed.</summary>
    /// <param name="dialect">Rules of the target.</param>
    /// <param name="find">Finds the difference of another table.</param>
    /// <returns>The difference.</returns>
    internal StructureDifference Follow(ISqlDialect dialect, Func<CatalogItem, StructureDifference?> find)
    {
        var types = new FollowedTypes(Stored!, Wanted!, find);
        try
        {
            var changes = Compare(dialect, types.Apply(), Wanted!);
            return this with { Details = [.. types.Details, .. changes], Problem = string.Empty };
        }
        catch (ArgumentException)
        {
            return this;
        }
    }

    /// <summary>Describes a view.</summary>
    /// <param name="wanted">Requested view.</param>
    /// <param name="stored">Stored view, or null.</param>
    /// <returns>The difference.</returns>
    private static StructureDifference CreateView(TableModel wanted, TableModel? stored)
    {
        if (stored is null)
        {
            return new(DifferenceKind.Missing, wanted.Item, wanted, null);
        }

        var isSame = StructureText.IsSame(Query(wanted), Query(stored));
        return new(isSame ? DifferenceKind.Same : DifferenceKind.Changed, stored.Item, wanted, stored) { Details = isSame ? [] : ["The query differs"] };
    }

    /// <summary>Reads the query of a view.</summary>
    /// <param name="view">View.</param>
    /// <returns>The query, or null when the source does not show it.</returns>
    private static string? Query(TableModel view) => view.Definition is { } definition ? ViewText.Parse(definition).Body : null;

    /// <summary>Counts the parts of a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The counts.</returns>
    private static string Contents(TableModel table)
    {
        var parts = new List<string> { Counts.Of(table.Columns.Count, "column") };
        foreach (var (count, noun) in ((int Count, string Noun)[])[(table.ForeignKeys.Count, "reference"), (table.Checks.Count, "check"), (table.Triggers.Count, "trigger")])
        {
            if (count != 0)
            {
                parts.Add(Counts.Of(count, noun));
            }
        }

        if (table.Indexes.Count != 0)
        {
            parts.Add(table.Indexes.Count == 1 ? "1 index" : $"{table.Indexes.Count:N0} indexes");
        }

        return string.Join(SqlList.Comma, parts);
    }

    /// <summary>Lists what differs between two tables.</summary>
    /// <param name="dialect">Rules of the target.</param>
    /// <param name="stored">Stored table.</param>
    /// <param name="wanted">Requested table.</param>
    /// <returns>One sentence for each difference.</returns>
    private static List<string> Compare(ISqlDialect dialect, TableModel stored, TableModel wanted)
    {
        var details = new List<string>();
        foreach (var change in dialect.Compare(stored, wanted))
        {
            if (!change.IsElsewhere)
            {
                details.Add(ChangeText.Describe(change));
            }
        }

        foreach (var step in dialect.Describe(stored, wanted))
        {
            details.Add(step.Summary);
        }

        foreach (var trigger in stored.Triggers)
        {
            if (DesignEdits.IndexOf(wanted.Triggers, other => other.Name == trigger.Name) < 0)
            {
                details.Add($"Remove trigger {trigger.Name}");
            }
        }

        foreach (var trigger in wanted.Triggers)
        {
            if (!SqlList.Contains(stored.Triggers, trigger))
            {
                details.Add($"{(DesignEdits.IndexOf(stored.Triggers, other => other.Name == trigger.Name) < 0 ? "Add" : "Change")} trigger {trigger.Name}");
            }
        }

        return details;
    }

    /// <summary>Checks whether the target can have a new table.</summary>
    /// <param name="dialect">Rules of the target.</param>
    /// <param name="table">Table.</param>
    /// <returns>The reason why it cannot, or an empty text.</returns>
    private static string Check(ISqlDialect dialect, TableModel table)
    {
        try
        {
            _ = (dialect.Features & DialectFeatures.Design) == 0 ? [] : DesignSteps.Write(dialect, null, table, []);
            return string.Empty;
        }
        catch (ArgumentException error)
        {
            return ErrorText.For(error);
        }
    }
}
