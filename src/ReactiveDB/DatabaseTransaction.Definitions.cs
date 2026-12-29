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
    internal static readonly Regex SchemaStatement = new(
        @"\A\s*(?:CREATE\s+SCHEMA\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?:(?<catalog>\w+)\s*\.\s*)?(?<name>\w+)"
        + @"|(?<drop>DROP)\s+SCHEMA\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?:(?<catalog>\w+)\s*\.\s*)?(?<name>\w+)(?:\s+(?<cascade>CASCADE)|\s+RESTRICT)?)\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Staged schemas and macros.</summary>
    private SqlDefinitions _definitions;

    /// <summary>Lists definition keys owned by a schema.</summary>
    /// <param name="keys">Definition catalog keys.</param>
    /// <param name="schema">Schema name.</param>
    /// <returns>Catalog keys.</returns>
    private static List<string> SchemaDefinitionKeys(IEnumerable<string> keys, string schema)
    {
        var types = new List<string>();
        foreach (var key in keys)
        {
            if (SqlSchemaNames.InSchema(key, schema))
            {
                types.Add(key);
            }
        }

        return types;
    }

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

    /// <summary>Captures the catalog and session state used to bind names. An export or import does not see the temporary objects of the session.</summary>
    /// <returns>Name scope for the staged catalog.</returns>
    private SqlNameScope NameScope() => _transfer
        ? new(_definitions with { TemporaryMacros = SqlDefinitions.Empty.TemporaryMacros }, MainPath, this, false)
        : new(_definitions, SqlPermissionContext.Current?.Path ?? SearchPath, this, HasTemporary());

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
        if (SqlTypeStatement.Match(sql) is { } type)
        {
            ChangeType(type);
            return true;
        }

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

        var schema = SchemaStatement.Match(SqlQuotedNames.Lower(sql.TrimEnd()));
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
        if (!groups["body"].Success)
        {
            DropMacroStatement(groups);
            return;
        }

        var schema = MacroSchema(groups);
        CreateMacro(match, schema);
    }

    /// <summary>Resolves and validates the namespace of a macro creation.</summary>
    /// <param name="groups">Parsed statement.</param>
    /// <returns>Stored schema spelling.</returns>
    /// <exception cref="FormatException">TEMP names a permanent schema.</exception>
    private string MacroSchema(GroupCollection groups)
    {
        var qualifier = groups["schema"];
        var isTemporary = groups["temporary"].Success;
        if (isTemporary && qualifier.Success && !qualifier.Value.Equals(SqlSchemaNames.Temporary, StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("TEMP macros must belong to the temp schema.");
        }

        if (qualifier.Success)
        {
            return NameScope().Schema(qualifier.Value);
        }

        return isTemporary ? SqlSchemaNames.Temporary : NameScope().Schema(SearchPath[0]);
    }

    /// <summary>Stores a validated macro in its namespace.</summary>
    /// <param name="match">Parsed creation.</param>
    /// <param name="schema">Owning schema.</param>
    /// <exception cref="FormatException">Creation options conflict.</exception>
    /// <exception cref="InvalidOperationException">The macro exists.</exception>
    private void CreateMacro(Match match, string schema)
    {
        var groups = match.Groups;
        var name = groups["name"].Value;
        var temporary = schema.Equals(SqlSchemaNames.Temporary, StringComparison.OrdinalIgnoreCase);
        var catalog = temporary ? _definitions.TemporaryMacros : _definitions.Macros;
        if (groups["replace"].Success && groups[Preserve].Success)
        {
            throw new FormatException("Cannot combine OR REPLACE with IF NOT EXISTS.");
        }

        var macro = SqlMacro.Create(match, schema);
        var key = temporary ? name : SqlSchemaNames.Key(schema, name);
        if (catalog.ContainsKey(key) && !groups["replace"].Success)
        {
            _ = groups[Preserve].Success ? macro : throw new InvalidOperationException($"Macro '{name}' already exists.");
            return;
        }

        if (!temporary)
        {
            RemoveSecurityObject(SqlSecurityObjectKind.Macro, key);
        }

        _definitions = temporary
            ? _definitions with { TemporaryMacros = catalog.SetItem(key, macro) }
            : _definitions with { Macros = catalog.SetItem(key, macro) };
    }

    /// <summary>Resolves a macro removal using explicit scope or session precedence.</summary>
    /// <param name="groups">Parsed removal.</param>
    private void DropMacroStatement(GroupCollection groups)
    {
        var name = groups["name"].Value;
        var qualifier = groups["schema"];
        var optional = groups[Optional].Success;
        if (qualifier.Success || groups["temporary"].Success)
        {
            if (optional && qualifier.Success && !MacroSchemaExists(qualifier.Value))
            {
                return;
            }

            var schema = MacroSchema(groups);
            var isTemporary = schema.Equals(SqlSchemaNames.Temporary, StringComparison.OrdinalIgnoreCase);
            DropMacro(isTemporary ? name : SqlSchemaNames.Key(schema, name), isTemporary, optional);
            return;
        }

        if (_definitions.TemporaryMacros.ContainsKey(name))
        {
            DropMacro(name, true, optional);
            return;
        }

        DropMacro(FindPermanentMacro(name), false, optional);
    }

    /// <summary>Checks whether an explicit macro namespace exists.</summary>
    /// <param name="schema">Namespace spelling.</param>
    /// <returns>Whether the namespace is available.</returns>
    private bool MacroSchemaExists(string schema) =>
        schema.Equals(SqlInformation.Schema, StringComparison.OrdinalIgnoreCase)
        || schema.Equals(SqlSchemaNames.Temporary, StringComparison.OrdinalIgnoreCase)
        || _definitions.Schemas.Contains(schema);

    /// <summary>Finds the first permanent macro along the session path.</summary>
    /// <param name="name">Leaf name.</param>
    /// <returns>The matching key or a missing default key.</returns>
    private string FindPermanentMacro(string name)
    {
        foreach (var schema in SearchPath)
        {
            var key = SqlSchemaNames.Key(schema, name);
            if (_definitions.Macros.ContainsKey(key))
            {
                return key;
            }
        }

        return SqlSchemaNames.Key(SearchPath[0], name);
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

        if (!temporary)
        {
            RemoveSecurityObject(SqlSecurityObjectKind.Macro, name);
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
            _ = groups[Preserve].Success ? name : throw new InvalidOperationException($"Schema '{SqlQuotedNames.Decode(name)}' already exists.");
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
            _ = groups[Optional].Success ? name : throw new KeyNotFoundException($"Unknown schema '{SqlQuotedNames.Decode(name)}'.");
            return;
        }

        var members = SchemaMembers(stored);
        var macros = SchemaDefinitionKeys(_definitions.Macros.Keys, stored);

        var types = SchemaDefinitionKeys(_definitions.Types.Keys, stored);
        if ((members.Count != 0 || macros.Count != 0 || types.Count != 0) && !groups["cascade"].Success)
        {
            throw new InvalidOperationException($"Schema '{SqlQuotedNames.Decode(stored)}' is not empty. Use CASCADE to drop its objects.");
        }

        foreach (var type in types)
        {
            DropType(type, true, true);
        }

        members = SchemaMembers(stored);
        Relations = Relations.RemoveAll(relation => SqlSchemaNames.InSchema(relation.Child, stored));
        foreach (var key in members)
        {
            Drop(key);
        }

        RemoveSchemaSecurity(stored, macros);

        _definitions = _definitions with { Schemas = _definitions.Schemas.Remove(stored), Macros = _definitions.Macros.RemoveRange(macros) };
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
