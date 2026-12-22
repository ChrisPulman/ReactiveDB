// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves constraints against the selected source tables before any rows are loaded.</summary>
internal sealed class SqliteImportPlan
{
    /// <summary>Supported declarations from the SQLite schema parser.</summary>
    private readonly SqliteImportKeys _keys = new();

    /// <summary>Initializes a new instance of the <see cref="SqliteImportPlan"/> class.</summary>
    /// <param name="entry">Selected source table.</param>
    internal SqliteImportPlan(SqliteSchemaEntry entry)
    {
        Info = SqliteLogicalRow.Describe(entry, _keys);
        NonBinary = SqliteImportIndexes.NonBinaryColumns(Info);
    }

    /// <summary>Gets the decoded source schema.</summary>
    internal SqliteTableInfo Info { get; }

    /// <summary>Gets columns whose comparison rules are not portable.</summary>
    internal HashSet<string>? NonBinary { get; }

    /// <summary>Builds destination constraints from validated identifiers, never from raw SQL fragments.</summary>
    /// <param name="profiles">Observed column storage.</param>
    /// <param name="selected">Only the source tables selected by this import.</param>
    /// <returns>Destination layout declaration.</returns>
    internal string Declaration(SqliteStorageProfile[] profiles, Dictionary<string, SqliteImportPlan> selected)
    {
        var declaration = SqliteImportSchema.Declaration(Info.Columns, profiles);
        if (_keys.Unique.Count == 0 && _keys.References.Count == 0 && _keys.Checks.IsEmpty)
        {
            return declaration;
        }

        var parts = new List<string> { declaration };
        foreach (var names in _keys.Unique)
        {
            if (Supports(names))
            {
                parts.Add($"UNIQUE ({string.Join(", ", names)})");
            }
        }

        foreach (var reference in _keys.References)
        {
            if (selected.TryGetValue(reference.Parent, out var parent) && parent.Supports(reference.Target))
            {
                parts.Add(Reference(reference, parent.Info.Name));
            }
        }

        AppendChecks(profiles, parts);
        return string.Join(", ", parts);
    }

    /// <summary>Constructs a reference to a selected parent using its original name.</summary>
    /// <param name="reference">Parsed components.</param>
    /// <param name="parent">Selected parent name.</param>
    /// <returns>Foreign key declaration.</returns>
    private static string Reference(SqlReference reference, string parent)
    {
        foreach (var name in reference.Local)
        {
            SqliteImportSchema.ValidateName(name);
        }

        var target = reference.Target.Length == 0 ? string.Empty : $" ({string.Join(", ", reference.Target)})";
        return $"FOREIGN KEY ({string.Join(", ", reference.Local)}) REFERENCES {parent}{target}";
    }

    /// <summary>Adds only checks that can be translated in full.</summary>
    /// <param name="profiles">Observed column types.</param>
    /// <param name="parts">Destination declarations.</param>
    private void AppendChecks(SqliteStorageProfile[] profiles, List<string> parts)
    {
        foreach (var tokens in _keys.Checks)
        {
            if (new SqliteImportCheck(tokens, Info, profiles).Translate() is { } check)
            {
                parts.Add(check);
            }
        }
    }

    /// <summary>Checks explicit column names or the implicit primary key for portable equality.</summary>
    /// <param name="names">Explicit columns, or empty for an implicit primary key.</param>
    /// <returns>Whether the key has binary comparison semantics.</returns>
    private bool Supports(string[] names)
    {
        foreach (var name in names)
        {
            SqliteImportSchema.ValidateName(name);
            if (NonBinary?.Contains(name) == true)
            {
                return false;
            }
        }

        if (names.Length == 0)
        {
            foreach (var column in Info.Columns)
            {
                if (column.PrimaryKeyOrdinal > 0 && column.HasNonBinaryCollation)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
