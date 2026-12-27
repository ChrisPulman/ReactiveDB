// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Catalog and session state used to bind relation names.</summary>
/// <param name="Definitions">Visible schemas and macros.</param>
/// <param name="Path">Session search path.</param>
/// <param name="Catalog">Catalog keys.</param>
/// <param name="HasTemporary">Whether any temporary relation may exist.</param>
internal readonly record struct SqlNameScope(SqlDefinitions Definitions, string[] Path, ISqlCatalogKeys Catalog, bool HasTemporary)
{
    /// <summary>Gets a value indicating whether the search path differs from <c>main</c>.</summary>
    internal bool PathChanged => Path is not [var only] || !only.Equals(SqlInformation.Schema, StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets a value indicating whether any statement may need rewriting.</summary>
    internal bool Active => HasTemporary || PathChanged || !Definitions.Schemas.IsEmpty || !Definitions.Macros.IsEmpty || !Definitions.TemporaryMacros.IsEmpty;

    /// <summary>Resolves an explicitly named schema.</summary>
    /// <param name="name">Schema name.</param>
    /// <returns>Stored spelling of the schema.</returns>
    /// <exception cref="KeyNotFoundException">The schema does not exist.</exception>
    internal string Schema(string name)
    {
        if (name.Equals(SqlSchemaNames.Temporary, StringComparison.OrdinalIgnoreCase))
        {
            return SqlSchemaNames.Temporary;
        }

        if (name.Equals(SqlInformation.Schema, StringComparison.OrdinalIgnoreCase))
        {
            return SqlInformation.Schema;
        }

        return Definitions.Schemas.TryGetValue(name, out var stored) || (SqlQuotedNames.Respell(name) is { } other && Definitions.Schemas.TryGetValue(other, out stored))
            ? stored
            : throw new KeyNotFoundException($"Unknown schema '{SqlQuotedNames.Decode(name)}'.");
    }

    /// <summary>Builds the catalog key of a relation. An existing relation keeps the form of a reserved word that it was stored with.</summary>
    /// <param name="schema">Stored schema name.</param>
    /// <param name="name">Relation name.</param>
    /// <returns>Catalog key.</returns>
    internal string Key(string schema, string name)
    {
        var key = SqlSchemaNames.Key(schema, name);
        if (Catalog.Contains(key) || SqlQuotedNames.Respell(name) is not { } other)
        {
            return key;
        }

        var stored = SqlSchemaNames.Key(schema, other);
        return Catalog.Contains(stored) ? stored : key;
    }

    /// <summary>Finds an unqualified relation in the temporary namespace, then along the search path.</summary>
    /// <param name="name">Relation name.</param>
    /// <returns>Catalog key, or null when not found.</returns>
    internal string? Find(string name)
    {
        var temporary = Key(SqlSchemaNames.Temporary, name);
        if (HasTemporary && Catalog.Contains(temporary))
        {
            return temporary;
        }

        foreach (var schema in Path)
        {
            var key = Key(schema, name);
            if (Catalog.Contains(key))
            {
                return key;
            }
        }

        return null;
    }
}
