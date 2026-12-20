// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Stages schemas, macros and session settings.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Schema creation and removal.</summary>
    private static readonly Regex SchemaStatement = new(
        @"\A\s*(?:CREATE\s+SCHEMA\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?:(?<catalog>\w+)\s*\.\s*)?(?<name>\w+)"
        + @"|(?<drop>DROP)\s+SCHEMA\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?:(?<catalog>\w+)\s*\.\s*)?(?<name>\w+)(?:\s+(?<cascade>CASCADE)|\s+RESTRICT)?)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Staged schemas and macros.</summary>
    private SqlDefinitions _definitions;

    /// <summary>Scans catalog keys for a temporary relation.</summary>
    /// <param name="tables">Catalog entries.</param>
    /// <returns>Whether a temporary relation exists.</returns>
    private static bool FindTemporary(ImmutableDictionary<string, ITableState> tables)
    {
        foreach (var pair in tables)
        {
            if (SqlSchemaNames.IsTemporary(pair.Key))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Validates the catalog qualifier and the schema name.</summary>
    /// <param name="groups">Parsed statement.</param>
    /// <returns>Schema name.</returns>
    /// <exception cref="KeyNotFoundException">Unknown catalog.</exception>
    /// <exception cref="FormatException">The name contains the reserved separator.</exception>
    private static string SchemaName(GroupCollection groups)
    {
        var catalog = groups["catalog"];
        if (catalog.Success && !catalog.Value.Equals(SqlInformation.Catalog, StringComparison.OrdinalIgnoreCase))
        {
            throw new KeyNotFoundException($"Unknown catalog '{catalog.Value}'.");
        }

        var name = groups["name"].Value;
        return name.Contains(SqlSchemaNames.Separator, StringComparison.Ordinal) ? throw new FormatException("Schema names cannot contain U+2040.") : name;
    }

    /// <summary>Captures the catalog and session state used to bind names.</summary>
    /// <returns>Name scope for the staged catalog.</returns>
    private SqlNameScope NameScope() => new(_definitions, Basis.SearchPath, this, HasTemporary());

    /// <summary>Checks the staged catalog for a temporary relation.</summary>
    /// <returns>Whether a temporary relation may exist.</returns>
    private bool HasTemporary()
    {
        if (Basis.HasTemporary)
        {
            return true;
        }

        foreach (var pair in _writes)
        {
            if (SqlSchemaNames.IsTemporary(pair.Key))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Applies a session, schema or macro statement.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>Whether the statement was handled.</returns>
    private bool Define(string sql)
    {
        if (Basis.Session.TryApply(sql, _definitions))
        {
            return true;
        }

        if (SqlMacro.Match(sql) is { } macro)
        {
            ChangeMacro(macro);
            return true;
        }

        var text = sql.AsSpan().TrimStart();
        if (!text.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("DROP", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var schema = SchemaStatement.Match(sql);
        if (!schema.Success)
        {
            return false;
        }

        ChangeSchema(schema.Groups);
        return true;
    }

    /// <summary>Creates, replaces or drops a macro.</summary>
    /// <param name="match">Parsed statement.</param>
    /// <exception cref="FormatException">Conflicting options or an invalid definition.</exception>
    /// <exception cref="InvalidOperationException">The macro exists.</exception>
    /// <exception cref="KeyNotFoundException">The macro does not exist.</exception>
    private void ChangeMacro(Match match)
    {
        var groups = match.Groups;
        var name = groups["name"].Value;
        var temporary = groups["temporary"].Success;
        if (!groups["body"].Success)
        {
            DropMacro(name, temporary || _definitions.TemporaryMacros.ContainsKey(name), groups[Optional].Success);
            return;
        }

        var catalog = temporary ? _definitions.TemporaryMacros : _definitions.Macros;
        if (groups["replace"].Success && groups[Preserve].Success)
        {
            throw new FormatException("Cannot combine OR REPLACE with IF NOT EXISTS.");
        }

        var macro = SqlMacro.Create(match);
        if (catalog.ContainsKey(name) && !groups["replace"].Success)
        {
            _ = groups[Preserve].Success ? macro : throw new InvalidOperationException($"Macro '{name}' already exists.");
            return;
        }

        _definitions = temporary
            ? _definitions with { TemporaryMacros = catalog.SetItem(name, macro) }
            : _definitions with { Macros = catalog.SetItem(name, macro) };
    }

    /// <summary>Removes a definition from the selected scope.</summary>
    /// <param name="name">Macro name.</param>
    /// <param name="temporary">Whether the temporary catalog is targeted.</param>
    /// <param name="optional">Whether a missing name is allowed.</param>
    /// <exception cref="KeyNotFoundException">The required macro is absent.</exception>
    private void DropMacro(string name, bool temporary, bool optional)
    {
        var catalog = temporary ? _definitions.TemporaryMacros : _definitions.Macros;
        if (!optional && !catalog.ContainsKey(name))
        {
            throw new KeyNotFoundException($"Unknown macro '{name}'.");
        }

        _definitions = temporary
            ? _definitions with { TemporaryMacros = catalog.Remove(name) }
            : _definitions with { Macros = catalog.Remove(name) };
    }

    /// <summary>Creates or drops a user schema.</summary>
    /// <param name="groups">Parsed statement.</param>
    /// <exception cref="KeyNotFoundException">Unknown catalog or schema.</exception>
    /// <exception cref="FormatException">The name contains the reserved separator.</exception>
    /// <exception cref="InvalidOperationException">Existing, built-in or nonempty schema.</exception>
    private void ChangeSchema(GroupCollection groups)
    {
        var name = SchemaName(groups);
        var builtin = name.ToUpperInvariant() is "MAIN" or "TEMP" or "INFORMATION_SCHEMA" or "PG_CATALOG";
        if (groups["drop"].Success)
        {
            DropSchema(name, builtin, groups);
            return;
        }

        if (builtin || _definitions.Schemas.Contains(name))
        {
            _ = groups[Preserve].Success ? name : throw new InvalidOperationException($"Schema '{name}' already exists.");
            return;
        }

        _definitions = _definitions with { Schemas = _definitions.Schemas.Add(name) };
    }

    /// <summary>Drops an empty schema, or a schema and its relations with CASCADE.</summary>
    /// <param name="name">Schema name.</param>
    /// <param name="builtin">Whether the schema is built in.</param>
    /// <param name="groups">Parsed statement.</param>
    /// <exception cref="InvalidOperationException">A built-in or nonempty schema, or an outside reference.</exception>
    /// <exception cref="KeyNotFoundException">The schema does not exist.</exception>
    private void DropSchema(string name, bool builtin, GroupCollection groups)
    {
        if (builtin)
        {
            throw new InvalidOperationException($"Built-in schema '{name}' cannot be dropped.");
        }

        if (!_definitions.Schemas.TryGetValue(name, out var stored))
        {
            _ = groups[Optional].Success ? name : throw new KeyNotFoundException($"Unknown schema '{name}'.");
            return;
        }

        var members = SchemaMembers(stored);
        if (members.Count != 0 && !groups["cascade"].Success)
        {
            throw new InvalidOperationException($"Schema '{stored}' is not empty. Use CASCADE to drop its objects.");
        }

        Relations = Relations.RemoveAll(relation => SqlSchemaNames.InSchema(relation.Child, stored));
        foreach (var key in members)
        {
            Drop(key);
        }

        _definitions = _definitions with { Schemas = _definitions.Schemas.Remove(stored) };
    }

    /// <summary>Lists staged and unchanged relations in a schema.</summary>
    /// <param name="schema">Schema name.</param>
    /// <returns>Catalog keys.</returns>
    private HashSet<string> SchemaMembers(string schema)
    {
        var members = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in _originals.Keys)
        {
            if (SqlSchemaNames.InSchema(key, schema))
            {
                _ = members.Add(key);
            }
        }

        foreach (var key in _writes.Keys)
        {
            if (SqlSchemaNames.InSchema(key, schema))
            {
                _ = members.Add(key);
            }
        }

        return members;
    }
}
