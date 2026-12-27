// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;
using static ReactiveDB.SqlInformation;

namespace ReactiveDB;

/// <summary>Relational projections over the same constraint descriptions.</summary>
internal static class SqlConstraintMetadata
{
    /// <summary>Common constraint identifiers.</summary>
    private const string Identity = "constraint_catalog constraint_schema constraint_name";

    /// <summary>Table constraints.</summary>
    private static readonly SqlMetadata Constraints = new($"{Identity} {Relation} constraint_type is_deferrable initially_deferred enforced nulls_distinct");

    /// <summary>Local components in declaration order.</summary>
    private static readonly SqlMetadata Keys = new($"{Identity} {Relation} column_name ordinal_position position_in_unique_constraint");

    /// <summary>Columns used by constraints, including referenced parent columns.</summary>
    private static readonly SqlMetadata Usage = new($"{Relation} column_name {Identity}");

    /// <summary>Foreign keys and referenced constraints.</summary>
    private static readonly SqlMetadata References = new($"{Identity} unique_constraint_catalog unique_constraint_schema unique_constraint_name match_option update_rule delete_rule");

    /// <summary>Predicate clauses.</summary>
    private static readonly SqlMetadata Checks = new($"{Identity} check_clause");

    /// <summary>Resolves a metadata relation against the current catalog.</summary>
    /// <param name="name">Unqualified upper case name.</param>
    /// <param name="tables">Captured relations.</param>
    /// <param name="statement">Selection.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Bound result.</returns>
    /// <exception cref="KeyNotFoundException">Unsupported relation.</exception>
    internal static SqlResult Query(string name, ImmutableDictionary<string, ITableState> tables, Match statement, CancellationToken token)
    {
        var entries = SqlConstraintInfo.Read(tables);
        return name switch
        {
            "TABLE_CONSTRAINTS" => Constraints.Bind(TableRows(entries), statement, token),
            "KEY_COLUMN_USAGE" => Keys.Bind(KeyRows(entries), statement, token),
            "CONSTRAINT_COLUMN_USAGE" => Usage.Bind(UsageRows(entries), statement, token),
            "REFERENTIAL_CONSTRAINTS" => References.Bind(ReferenceRows(entries), statement, token),
            "CHECK_CONSTRAINTS" => Checks.Bind(CheckRows(entries), statement, token),
            _ => throw new KeyNotFoundException($"Unknown information_schema relation '{name}'."),
        };
    }

    /// <summary>Enumerates all declared constraints.</summary>
    /// <param name="entries">Constraint definitions.</param>
    /// <returns>Enforcement flags and names.</returns>
    private static IEnumerable<object?[]> TableRows(IEnumerable<SqlConstraintInfo> entries)
    {
        foreach (var entry in entries)
        {
            yield return [Catalog, Schema, entry.Name, Catalog, Schema, SqlQuotedNames.DecodeKey(entry.Table), entry.Kind, No, No, Yes, entry.Kind == "UNIQUE" ? Yes : null];
        }
    }

    /// <summary>Enumerates primary, unique and foreign key components.</summary>
    /// <param name="entries">Constraint definitions.</param>
    /// <returns>Column ordinals.</returns>
    private static IEnumerable<object?[]> KeyRows(IEnumerable<SqlConstraintInfo> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.Check is not null)
            {
                continue;
            }

            for (var index = 0; index < entry.Columns.Length; index++)
            {
                yield return [Catalog, Schema, entry.Name, Catalog, Schema, SqlQuotedNames.DecodeKey(entry.Table), SqlQuotedNames.Decode(entry.Columns[index]), index + 1, entry.Positions?[index]];
            }
        }
    }

    /// <summary>Lists the fields needed to enforce each constraint.</summary>
    /// <param name="entries">Constraint definitions.</param>
    /// <returns>Referenced fields.</returns>
    private static IEnumerable<object?[]> UsageRows(IEnumerable<SqlConstraintInfo> entries)
    {
        foreach (var entry in entries)
        {
            var owner = entry.Target ?? entry;
            foreach (var column in owner.Columns)
            {
                yield return [Catalog, Schema, SqlQuotedNames.DecodeKey(owner.Table), SqlQuotedNames.Decode(column), Catalog, Schema, entry.Name];
            }
        }
    }

    /// <summary>Resolves references to the corresponding unique key.</summary>
    /// <param name="entries">Constraint definitions.</param>
    /// <returns>Referential actions.</returns>
    private static IEnumerable<object?[]> ReferenceRows(IEnumerable<SqlConstraintInfo> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.Target is { } target)
            {
                yield return [Catalog, Schema, entry.Name, Catalog, Schema, target.Name, "NONE", "NO ACTION", "NO ACTION"];
            }
        }
    }

    /// <summary>Lists check predicates.</summary>
    /// <param name="entries">Constraint definitions.</param>
    /// <returns>Check names and clauses.</returns>
    private static IEnumerable<object?[]> CheckRows(IEnumerable<SqlConstraintInfo> entries)
    {
        foreach (var entry in entries)
        {
            if (entry.Check is not null)
            {
                yield return [Catalog, Schema, entry.Name, entry.Check];
            }
        }
    }
}
