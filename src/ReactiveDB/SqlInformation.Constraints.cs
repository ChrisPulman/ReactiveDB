// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Constraint metadata for captured relations.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Native constraint projection.</summary>
    private static readonly SqlMetadata ConstraintsMetadata = new(
        "database_name database_oid schema_name schema_oid table_name table_oid constraint_index constraint_type constraint_text expression "
        + "constraint_column_indexes constraint_column_names constraint_name referenced_table referenced_column_names");

    /// <summary>Adds a constraint with one dictionary lookup.</summary>
    /// <param name="grouped">Constraints grouped by relation.</param>
    /// <param name="constraint">Constraint to append.</param>
    private static void AddConstraint(Dictionary<string, List<SqlConstraintInfo>> grouped, SqlConstraintInfo constraint)
    {
        ref var list = ref CollectionsMarshal.GetValueRefOrAddDefault(grouped, constraint.Table, out _);
        list ??= [];
        list.Add(constraint);
    }

    /// <summary>Enumerates declared keys, references and predicates.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Constraint metadata records.</returns>
    private IEnumerable<object?[]> ConstraintsRows(CancellationToken token)
    {
        var grouped = new Dictionary<string, List<SqlConstraintInfo>>(StringComparer.Ordinal);
        foreach (var constraint in SqlConstraintInfo.Read(tables))
        {
            token.ThrowIfCancellationRequested();
            AddConstraint(grouped, constraint);
        }

        var identity = 0;
        foreach (var (name, entry, id) in Relations(token))
        {
            if (!grouped.TryGetValue(name, out var constraints))
            {
                continue;
            }

            var (schema, relation) = SqlSchemaNames.Present(name);
            foreach (var constraint in constraints)
            {
                token.ThrowIfCancellationRequested();
                var indexes = new int[constraint.Columns.Length];
                var layout = ((SqlTable)entry).Layout;
                for (var index = 0; index < indexes.Length; index++)
                {
                    indexes[index] = layout.Selectors.IndexOf(constraint.Columns[index]);
                }

                yield return [Catalog, 0, schema, SchemaId(schema), relation, id, identity, constraint.Kind,
                    null, constraint.Check, indexes, SqlQuotedNames.Decode(constraint.Columns), constraint.Name,
                    constraint.Target is null ? null : SqlSchemaNames.Present(constraint.Target.Table).Name, constraint.Target is null ? null : SqlQuotedNames.Decode(constraint.Target.Columns)];
                identity++;
            }
        }
    }
}
