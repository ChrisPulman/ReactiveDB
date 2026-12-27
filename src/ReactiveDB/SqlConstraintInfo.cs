// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>One constraint with ordered local columns and optional referenced key.</summary>
/// <param name="Table">Declaring relation.</param>
/// <param name="Name">Declared or generated constraint name.</param>
/// <param name="Kind">SQL constraint type.</param>
/// <param name="Columns">Local column names.</param>
/// <param name="Check">Check predicate.</param>
/// <param name="Target">Referenced key for a foreign key.</param>
/// <param name="Positions">Referenced ordinals in local order.</param>
internal sealed record SqlConstraintInfo(string Table, string Name, string Kind, string[] Columns, string? Check = null, SqlConstraintInfo? Target = null, int[]? Positions = null)
{
    /// <summary>Describes keys, predicates and references in one catalog version.</summary>
    /// <param name="tables">User relations.</param>
    /// <returns>Constraint descriptions.</returns>
    internal static IEnumerable<SqlConstraintInfo> Read(ImmutableDictionary<string, ITableState> tables)
    {
        foreach (var (name, entry) in tables)
        {
            if (entry is not SqlTable table)
            {
                continue;
            }

            var layout = table.Layout;
            if (layout.Positions.Length != 0)
            {
                yield return Key(name, layout, -1);
            }

            for (var index = 0; index < layout.EmptyIndexes.Length; index++)
            {
                yield return Key(name, layout, index);
            }

            foreach (var reference in layout.References)
            {
                yield return Foreign(name, layout, reference, tables);
            }

            foreach (var check in Checks(name, layout))
            {
                yield return check;
            }
        }
    }

    /// <summary>Creates a key description from its bound index.</summary>
    /// <param name="name">Table identifier.</param>
    /// <param name="layout">Table definition.</param>
    /// <param name="index">Unique key offset or minus one for primary.</param>
    /// <returns>Ordered key components.</returns>
    private static SqlConstraintInfo Key(string name, SqlLayout layout, int index)
    {
        var positions = index < 0 ? layout.Positions : layout.EmptyIndexes[index].Positions;
        var columns = Array.ConvertAll(positions, offset => layout.Columns[offset].Name);
        if (!layout.KeyNames.TryGetValue(index, out var label))
        {
            var suffix = index < 0 ? "pkey" : "key";
            label = $"{SqlQuotedNames.DecodeKey(name)}_{string.Join('_', SqlQuotedNames.Decode(columns))}_{suffix}";
        }

        return new(name, SqlQuotedNames.Decode(label), index < 0 ? "PRIMARY KEY" : "UNIQUE", columns);
    }

    /// <summary>Matches the order of each local column to the referenced index.</summary>
    /// <param name="name">Child table.</param>
    /// <param name="layout">Child schema.</param>
    /// <param name="reference">Declared reference.</param>
    /// <param name="tables">Visible entries.</param>
    /// <returns>Referencing columns and target key.</returns>
    private static SqlConstraintInfo Foreign(string name, SqlLayout layout, SqlReference reference, ImmutableDictionary<string, ITableState> tables)
    {
        _ = tables.TryGetKey(reference.Parent, out var parentName);
        var parent = ((SqlTable)tables[parentName]).Layout;
        var relation = SqlRelation.Bind(name, layout, reference, parent);
        var target = Key(parentName, parent, relation.Index);
        var columns = new string[reference.Local.Length];
        var positions = new int[columns.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            var offset = layout.Selectors.IndexOf(reference.Local[index]);
            columns[index] = layout.Columns[offset].Name;
            positions[index] = Array.IndexOf(relation.Projection.Positions, offset) + 1;
        }

        var child = $"{SqlQuotedNames.DecodeKey(name)}_{string.Join('_', SqlQuotedNames.Decode(columns))}";
        var label = $"{child}_{SqlQuotedNames.DecodeKey(target.Table)}_{string.Join('_', SqlQuotedNames.Decode(target.Columns))}_fkey";
        return new(name, label, "FOREIGN KEY", columns, Target: target, Positions: positions);
    }

    /// <summary>Reports explicit null restrictions and predicates without evaluating them.</summary>
    /// <param name="name">Table identifier.</param>
    /// <param name="layout">Bound schema.</param>
    /// <returns>Check clauses and participating fields.</returns>
    private static IEnumerable<SqlConstraintInfo> Checks(string name, SqlLayout layout)
    {
        foreach (var column in layout.Columns)
        {
            if (column.Required)
            {
                yield return new(name, $"{SqlQuotedNames.DecodeKey(name)}_{SqlQuotedNames.Decode(column.Name)}_not_null", "CHECK", [column.Name], $"{SqlQuotedNames.Write(column.Name)} IS NOT NULL");
            }
        }

        for (var index = 0; index < layout.CheckExpressions.Length; index++)
        {
            var expression = layout.CheckExpressions[index];
            var columns = new List<string>();
            for (var match = SqlSchemaText.Tokens.Match(expression); match.Success; match = match.NextMatch())
            {
                var offset = layout.Selectors.IndexOf(match.Value);
                if (offset >= 0 && !columns.Contains(layout.Columns[offset].Name))
                {
                    columns.Add(layout.Columns[offset].Name);
                }
            }

            yield return new(name, $"{SqlQuotedNames.DecodeKey(name)}_check_{index + 1}", "CHECK", columns.ToArray(), SqlQuotedNames.Restore(expression));
        }
    }
}
