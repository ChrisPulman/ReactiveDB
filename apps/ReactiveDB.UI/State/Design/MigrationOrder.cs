// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Orders tables so that each one comes after the tables that it refers to.</summary>
/// <param name="differences">Tables with their requested definitions.</param>
internal sealed class MigrationOrder(IReadOnlyList<StructureDifference> differences)
{
    /// <summary>Tables in their new order.</summary>
    private readonly List<StructureDifference> _sorted = [];

    /// <summary>Tables by name.</summary>
    private readonly Dictionary<(string? Schema, string Name), StructureDifference> _known = Index(differences);

    /// <summary>Tables that were visited.</summary>
    private readonly HashSet<(string? Schema, string Name)> _visited = [];

    /// <summary>Sorts tables. References that form a circle are added after all tables exist.</summary>
    /// <returns>The tables without those references, and the complete definitions of the tables that get them later.</returns>
    internal (List<StructureDifference> Tables, List<(TableModel Before, TableModel After)> Later) Sort()
    {
        foreach (var difference in differences)
        {
            Visit(difference, Definition, static table => table.ForeignKeys);
        }

        var later = new List<(TableModel Before, TableModel After)>();
        var ready = new HashSet<(string? Schema, string Name)>();
        for (var index = 0; index < _sorted.Count; index++)
        {
            var table = _sorted[index].Wanted!;
            _ = ready.Add(Key(table.Item));
            var kept = DesignEdits.Without(table.ForeignKeys, key => _known.ContainsKey(Key(key.Target)) && !ready.Contains(Key(key.Target)));
            if (kept.Count == table.ForeignKeys.Count)
            {
                continue;
            }

            var before = table with { ForeignKeys = kept };
            _sorted[index] = _sorted[index] with { Wanted = before };
            later.Add((Current(before), Current(table)));
        }

        return (_sorted, later);
    }

    /// <summary>Sorts tables that are removed, so that each one goes before the tables that it refers to.</summary>
    /// <returns>The tables.</returns>
    internal List<StructureDifference> SortRemoved()
    {
        foreach (var difference in differences)
        {
            Visit(difference, Definition, static table => table.ForeignKeys);
        }

        _sorted.Reverse();
        return _sorted;
    }

    /// <summary>Sorts views, so that each one comes after the views that it reads.</summary>
    /// <returns>The views.</returns>
    internal List<StructureDifference> SortViews()
    {
        foreach (var difference in differences)
        {
            Visit(difference, Definition, Views);
        }

        return _sorted;
    }

    /// <summary>Finds tables by name.</summary>
    /// <param name="differences">Tables.</param>
    /// <returns>The tables.</returns>
    private static Dictionary<(string? Schema, string Name), StructureDifference> Index(IReadOnlyList<StructureDifference> differences)
    {
        var known = new Dictionary<(string? Schema, string Name), StructureDifference>();
        foreach (var difference in differences)
        {
            known[Key(difference.Item)] = difference;
        }

        return known;
    }

    /// <summary>Reads the definition that decides about the order.</summary>
    /// <param name="difference">Table or view.</param>
    /// <returns>The definition.</returns>
    private static TableModel Definition(StructureDifference difference) => difference.Wanted ?? difference.Stored!;

    /// <summary>Identifies a table.</summary>
    /// <param name="item">Table.</param>
    /// <returns>Its schema and name.</returns>
    private static (string? Schema, string Name) Key(CatalogItem item) => (item.Schema, item.Name);

    /// <summary>Describes a table as it is after its own steps.</summary>
    /// <param name="table">Requested table.</param>
    /// <returns>The table without original names.</returns>
    private static TableModel Current(TableModel table) => table with { Columns = SqlList.Map(table.Columns, static column => column with { Original = column.Name }) };

    /// <summary>Lists the views that a view reads as references.</summary>
    /// <param name="view">View.</param>
    /// <returns>The references.</returns>
    private List<ForeignKeyModel> Views(TableModel view)
    {
        var used = new List<ForeignKeyModel>();
        foreach (var other in differences)
        {
            if (!ReferenceEquals(Definition(other), view) && SqlExpression.Mentions(view.Definition, other.Item.Name))
            {
                used.Add(new(null, [], other.Item, []));
            }
        }

        return used;
    }

    /// <summary>Adds a table after the tables that it needs.</summary>
    /// <param name="difference">Table or view.</param>
    /// <param name="definition">Reads its definition.</param>
    /// <param name="needs">Finds what it needs.</param>
    private void Visit(StructureDifference difference, Func<StructureDifference, TableModel> definition, Func<TableModel, IReadOnlyList<ForeignKeyModel>> needs)
    {
        // The path is kept outside the call stack, because a chain of references can be very long.
        var path = new Stack<(StructureDifference Difference, bool IsDone)>();
        path.Push((difference, false));
        while (path.TryPop(out var step))
        {
            if (step.IsDone)
            {
                _sorted.Add(step.Difference);
                continue;
            }

            if (!_visited.Add(Key(step.Difference.Item)))
            {
                continue;
            }

            path.Push((step.Difference, true));
            foreach (var need in needs(definition(step.Difference)))
            {
                if (_known.TryGetValue(Key(need.Target), out var other))
                {
                    path.Push((other, false));
                }
            }
        }
    }
}
